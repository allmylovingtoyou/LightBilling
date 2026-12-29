using LightBilling.NetworkSync;
using Microsoft.EntityFrameworkCore;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Api.Client;
using Api.House;
using Api.Requests;
using Api.Requests.Extensions;
using Api.Responses;
using Db;
using Domain.Client;
using Domain.Tariff;
using LightBilling.Extensions;
using LightBilling.Interfaces;
using LightBilling.Mapping;
using LightBilling.Repositories;

namespace LightBilling.Services
{
    public class ClientService : IClientService
    {
        private readonly ClientMapper _mapper;
        private readonly ClientRepository _repository;

        private readonly NetworkPreview _preview;

        public ClientService(ClientMapper mapper, ClientRepository repository, NetworkPreview preview)
        {
            _preview = preview;
            _mapper = mapper;
            _repository = repository;
        }

        public async Task<ClientDto> ById(int id)
        {
            using (var db = new ApplicationDbContext())
            {
                await using var read = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead);
                var result = await db.Clients.FindAsync(id);

                if (result == null)
                {
                    throw new InternalExceptions.NotFoundException(id.ToString());
                }

                var dto = _mapper.ToDto(result);
                dto.Version = await ClientJournal.Version(db, id);
                return dto;
            }
        }

        /// <inheritdoc />
        public async Task<ClientDto> Create(ClientDto request)
        {
            using (var db = new ApplicationDbContext())
            {
                await using var tx = await IpPool.BeginChange(db);
                await IpPool.CheckAssignment(db, request.GreyAddressId, request.WhiteAddressId, null);
                var client = _mapper.ToEntity(request);

                CreateTariffs(request, client);
                await AddNetworkAddresses(request, db);

                var result = await db.Clients.AddAsync(client);
                await db.SaveChangesAsync();
                await ClientJournal.Record(db, client.Id, null);
                await tx.CommitAsync();
                _preview.RequestRefresh();

                return await ById(result.Entity.Id);
            }
        }

        private static async Task AddNetworkAddresses(ClientDto request, ApplicationDbContext db)
        {
            if (request.WhiteAddressId.HasValue)
            {
                var gray = await db.GreyAddresses.FindAsync(request.GreyAddressId);
                if (gray.White == null || gray.White.Id != request.WhiteAddressId)
                {
                    var white = db.WhiteAddresses.Find(request.WhiteAddressId.Value);
                    gray.White = white;
                }
            }
        }

        public Task<PageResponse<ClientInfoDto>> GetPage(PageRequest<ClientFilter> request)
        {
            using (var db = new ApplicationDbContext())
            {
                var dbResult = db.Clients.AsQueryable();

                dbResult = Filter(request, dbResult);

                dbResult = Sort(request, dbResult);


                var total = dbResult.Count();
                var r = dbResult.Skip(request.Skip).Take(request.Limit).ToList();

                var result = new PageResponse<ClientInfoDto>
                {
                    Data = _mapper.ToInfoDto(r),
                    Total = total
                };

                return Task.FromResult(result);
            }
        }

        public async Task<ClientDto> Update(ClientUpdateDto request)
        {
            //TODO need implement validator

            using (var db = new ApplicationDbContext())
            {
                await using var tx = await IpPool.BeginChange(db);
                var client = db.Clients
                    .AsQueryable();

                var toUpdate = client.FirstOrDefault(h => h.Id == request.Id);

                if (toUpdate == null || toUpdate.IsDeleted)
                {
                    throw new InternalExceptions.NotFoundException($"{nameof(Client)} with id  {request.Id}");
                }

                if (request.Version.HasValue && request.Version != await ClientJournal.Version(db, request.Id))
                    throw new AddressConflict("Карточка изменилась. Откройте её заново.");
                var before = await ClientJournal.Read(db, request.Id);
                await IpPool.CheckAssignment(db, request.GreyAddressId, request.WhiteAddressId, toUpdate.GreyAddressId);
                toUpdate.FullName = request.FullName;
                toUpdate.PassportData = request.PassportData;
                toUpdate.PhoneNumber = request.PhoneNumber;
                toUpdate.Login = request.Login;
                toUpdate.Password = request.Password;
                toUpdate.HwIpAddress = request.HwIpAddress;
                toUpdate.HwPort = request.HwPort;
                toUpdate.Comment = request.Comment;
                toUpdate.Credit = request.Credit;
                toUpdate.IsActive = request.IsActive;
                toUpdate.HouseId = request.HouseId;
                toUpdate.ApartmentNumber = request.ApartmentNumber;
                toUpdate.CreditValidFrom = request.CreditValidFrom;
                toUpdate.CreditValidTo = request.CreditValidTo;
                toUpdate.MacAddress = request.MacAddress;

                if (toUpdate.GreyAddressId != request.GreyAddressId)
                {
                    await ReleaseAddresses(db, toUpdate);
                    toUpdate.GreyAddressId = request.GreyAddressId;
                }
                UpdateTariffs(request, toUpdate);
                await WhiteAddressUpdate(request, db, toUpdate);



                await db.SaveChangesAsync();
                await ClientJournal.Record(db, request.Id, before);
                await tx.CommitAsync();
                _preview.RequestRefresh();
                return await ById(toUpdate.Id);
            }
        }

        public async Task<ClientDto> Delete(int id)
        {
            using (var db = new ApplicationDbContext())
            {
                await using var tx = await IpPool.BeginChange(db);
                var client = await db.Clients.FindAsync(id);

                if (client == null)
                {
                    throw new InternalExceptions.NotFoundException($"{nameof(Client)} with id  {id}");
                }

                if (client.IsDeleted && !client.GreyAddressId.HasValue) return _mapper.ToDto(client);
                var before = await ClientJournal.Read(db, id);
                await ReleaseAddresses(db, client);
                client.IsDeleted = true;
                await db.SaveChangesAsync();
                await ClientJournal.Record(db, id, before, deleted: true);
                await tx.CommitAsync();
                _preview.RequestRefresh();

                return _mapper.ToDto(client);
            }
        }

        public async Task<double> UpdateBalance(double newBalance, int clientId)
        {
            using (var db = new ApplicationDbContext())
            {
                var client = await db.Clients.FindAsync(clientId);
                client.Balance = newBalance;
                await db.SaveChangesAsync();
                _preview.RequestRefresh();
                return client.Balance;
            }
        }

        private static async Task ReleaseAddresses(ApplicationDbContext db, Client client)
        {
            if (client.GreyAddressId is not int greyId)
                return;

            var grey = await db.GreyAddresses.Include(g => g.White).SingleAsync(g => g.Id == greyId);
            if (grey.ClientId == null || grey.ClientId == client.Id)
            {
                if (grey.White != null)
                    grey.White.GrayAddressId = null;
                grey.ClientId = null;
            }
            client.GreyAddress = null;
            client.GreyAddressId = null;
        }

        private static async Task WhiteAddressUpdate(ClientUpdateDto request, ApplicationDbContext db, Client toUpdate)
        {
            if (!toUpdate.GreyAddressId.HasValue) return;
            if (request.WhiteAddressId.HasValue)
            {
                var grey = await db.GreyAddresses.FindAsync(toUpdate.GreyAddressId);
                if (grey.White?.Id != request.WhiteAddressId)
                {
                    var white = await db.WhiteAddresses.FindAsync(request.WhiteAddressId);
                    grey.White = white;
                }
            }
            else
            {
                if (toUpdate.GreyAddressId != null)
                {
                    var grey = await db.GreyAddresses.FindAsync(toUpdate.GreyAddressId);
                    if (grey.White != null)
                    {
                        grey.White.GrayAddress = null;
                    }
                }
            }
        }

        //TODO refactor this after tests writing
        private static void UpdateTariffs(ClientUpdateDto request, Client toUpdate)
        {
            var currentTariffIds = toUpdate.JoinTariffs
                .Select(x => x.TariffId)
                .ToList();

            var toAdd = request.TariffIds.Except(currentTariffIds)
                .ToList();

            var toDel = currentTariffIds.Except(request.TariffIds)
                .ToList();
            foreach (var i in toDel)
            {
                toUpdate.JoinTariffs = toUpdate.JoinTariffs.Where(x => x.TariffId != i)
                    .ToList();
            }

            foreach (var i in toAdd)
            {
                toUpdate.JoinTariffs.Add(new JoinClientsTariffs
                {
                    ClientId = toUpdate.Id,
                    TariffId = i
                });
            }
        }

        private static void CreateTariffs(ClientDto request, Client client)
        {
            if (request.TariffIds is { Count: > 0 })
            {
                var joins = client.JoinTariffs = new List<JoinClientsTariffs>();
                foreach (var tariffId in request.TariffIds)
                {
                    joins.Add(new JoinClientsTariffs {Client = client, TariffId = tariffId});
                }
            }
        }

        private static IQueryable<Client> Filter(PageRequest<ClientFilter> request, IQueryable<Client> dbResultMain)
        {
            var filter = request.Filter;
            if (filter != null)
            {

                if (filter.FullName !=  null)
                {
                    dbResultMain = dbResultMain.Where(x => x.FullName.ToLower().Contains(filter.FullName.ToLower()));
                }

                if (!string.IsNullOrWhiteSpace(filter.CompositeAddress))
                {
                    var address = filter.CompositeAddress.Trim().ToLowerInvariant();
                    dbResultMain = dbResultMain.Where(x => x.House != null &&
                        (x.House.Address + " " + x.House.Number + " " + x.House.AdditionalNumber + " " + x.House.Porch)
                            .ToLower().Contains(address));
                }

                if (filter.Composite !=  null)
                {
                    dbResultMain = dbResultMain.Where(x => x.FullName.ToLower().Contains(filter.Composite.ToLower()));
                }

                if (filter.Id != null)
                {
                    dbResultMain = dbResultMain.Where(x => x.Id == filter.Id);
                }

                if (filter.Login != null)
                {
                    dbResultMain = dbResultMain.Where(x => x.Login.ToLower().Contains(filter.Login.ToLower()));
                }
            }

            dbResultMain = dbResultMain.Where(x => !x.IsDeleted);
            return dbResultMain;
        }

        private static IQueryable<Client> Sort(PageRequest<ClientFilter> request, IQueryable<Client> dbResult)
        {
            var sort = request.Sort;
            if (sort?.FieldName == null)
            {
                return dbResult;
            }

            if (sort.FieldName.Equals(nameof(Client.Id).ToLowerInvariant()))
            {
                dbResult = sort.Order == SortType.Asc
                    ? dbResult.OrderBy(x => x.Id)
                    : dbResult.OrderByDescending(x => x.Id);
            }

            if (sort.FieldName.Equals(nameof(Client.FullName).ToLowerInvariant()))
            {
                dbResult = sort.Order == SortType.Asc
                    ? dbResult.OrderBy(x => x.FullName)
                    : dbResult.OrderByDescending(x => x.FullName);
            }

            return dbResult;
        }
    }
}
