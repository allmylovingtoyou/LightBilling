using System.Linq;
using Domain.Network;
using LightBilling.NetworkSync;
using System;
using Api.Payment;
using Api.Report;
using Microsoft.Extensions.Logging.Abstractions;
using System.Threading.Tasks;
using Api.Client;
using LightBilling.Mapping;
using LightBilling.Repositories;
using LightBilling.Services;
using LightBillingTests.common;
using NUnit.Framework;

namespace LightBillingTests.Services
{
    [TestFixture]
    public class ClientServiceTests : AbstractIntegrationTests
    {
        private ClientService _service;
        private ClientRepository _repository;

        [SetUp]
        public void Setup()
        {
            var white = new WhiteAddressMapper();
            var grey = new GreyAddressMapper(white);
            var house = new HouseMapper(new SubnetMapper(grey));
            _repository = new ClientRepository();
            _service = new ClientService(new ClientMapper(house, grey, white, new TariffMapper()), _repository,
                new NetworkPreview(NullLogger<NetworkPreview>.Instance));
        }

        [Test]
        public async Task PaymentsUpdateBalanceAndAppearInUtcRange()
        {
            var client = await _service.Create(new ClientDto { FullName = "Payment test" });
            var id = client.Id.Value;
            var payments = new PaymentService(NullLogger<PaymentService>.Instance,
                new PaymentRepository(), _service);
            await payments.AddPayment(new PaymentAddDto { ClientId = id, Amount = 50 });
            var result = await payments.AddPayment(new PaymentAddDto { ClientId = id, Amount = -12.5 });
            Assert.That(result.Balance, Is.EqualTo(37.5));
            Assert.That((await _repository.ById(id)).Balance, Is.EqualTo(37.5));

            var day = DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Utc);
            var report = new ReportService().PaymentReport(new PaymentReportRequest
            {
                ClientId = id, From = day.AddDays(-1), To = day.AddDays(1)
            });
            Assert.That(report, Has.Count.EqualTo(2));
        }

        [Test]
        public async Task AddressFilterMatchesStreetAndHouseBeforePaging()
        {
            var house = Db.Houses.Add(new Domain.House.House { Address = "Тестовая", Number = "17" });
            await Db.SaveChangesAsync();
            await _service.Create(new ClientDto { FullName = "House test", HouseId = house.Entity.Id });
            await _service.Create(new ClientDto { FullName = "Тестовая 17" });
            var request = new Api.Requests.PageRequest<ClientFilter>
            {
                Limit = 1, Filter = new ClientFilter { CompositeAddress = "  СТОВАЯ 17 " }
            };
            var result = await _service.GetPage(request);
            Assert.That(result.Total, Is.EqualTo(1));
            Assert.That(result.Data[0].FullName, Is.EqualTo("House test"));
            request.Filter.FullName = "Other";
            Assert.That((await _service.GetPage(request)).Total, Is.Zero);
        }

        [Test]
        public async Task ReservationsAndDuplicatesBlockAssignment()
        {
            var grey = new GreyAddress { Address = "10.0.0.10" };
            var white = new WhiteAddress { Address = "192.0.2.10" };
            Db.AddRange(grey, white);
            await Db.SaveChangesAsync();
            var dto = new ClientDto { FullName = "Test", GreyAddressId = grey.Id, WhiteAddressId = white.Id };
            await IpPool.Reserve(Db, "white", white.Id, "test", null);
            Assert.ThrowsAsync<AddressConflict>(async () => await _service.Create(dto));
            Assert.ThrowsAsync<AddressConflict>(async () => await IpPool.Reserve(Db, "white", white.Id, "other", null));
            await IpPool.Reserve(Db, "white", white.Id, null, "test");
            await IpPool.Reserve(Db, "grey", grey.Id, "test", null);
            Assert.ThrowsAsync<AddressConflict>(async () => await _service.Create(dto));
            await IpPool.Reserve(Db, "grey", grey.Id, null, "test");
            var client = await _service.Create(dto);
            Assert.ThrowsAsync<AddressConflict>(async () => await IpPool.Reserve(Db, "grey", grey.Id, "test", null));
            await _service.Delete(client.Id.Value);
            Db.GreyAddresses.Add(new GreyAddress { Address = " 10.0.0.10 " });
            await Db.SaveChangesAsync();
            var rows = await IpPool.Read(Db);
            Assert.That(rows.Count(r => r.Address == "10.0.0.10" && r.Issues.Contains("duplicate")), Is.EqualTo(2));
            Assert.ThrowsAsync<AddressConflict>(async () => await _service.Create(dto));
        }

        [Test]
        public async Task JournalTracksChangesAndResumesOnlyTemporaryBlocks()
        {
            var c = await _service.Create(new ClientDto {FullName = "History", Balance = -125});
            var id = c.Id.Value;
            Assert.That(Db.ClientEvents.Any(e => e.ClientId == id && e.Kind == "connect"), Is.True);
            await ClientJournal.Apply(Db, id, new("day", c.Version));
            c = await _service.ById(id);
            Assert.That(c.Credit, Is.EqualTo(125));
            Assert.That(c.Balance, Is.EqualTo(-125));
            Assert.That(Db.Payments.Any(p => p.ClientId == id), Is.False);
            Assert.ThrowsAsync<AddressConflict>(async () => await ClientJournal.Apply(Db, id, new("month", c.Version)));
            await ClientJournal.Apply(Db, id, new("month", c.Version, Replace: true));
            c = await _service.ById(id);
            Assert.That(c.CreditValidTo.Value.AddSeconds(1).Day, Is.EqualTo(1));
            await ClientJournal.Apply(Db, id, new("manual", c.Version, DateTimeOffset.UtcNow.AddDays(2), 200, true));
            c = await _service.ById(id);
            Assert.That(c.Credit, Is.EqualTo(200));
            await ClientJournal.Apply(Db, id, new("pause", c.Version, DateTimeOffset.UtcNow.AddHours(1)));
            Assert.That((await _service.ById(id)).IsActive, Is.False);
            Assert.That(await ClientJournal.ResumeDue(Db, DateTimeOffset.UtcNow.AddHours(2)), Is.EqualTo(1));
            c = await _service.ById(id);
            Assert.That(c.IsActive, Is.True);
            await ClientJournal.Apply(Db, id, new("pause", c.Version, DateTimeOffset.UtcNow.AddHours(1)));
            await ClientJournal.Apply(Db, id, new("permanent", (await _service.ById(id)).Version));
            Assert.That(await ClientJournal.ResumeDue(Db, DateTimeOffset.UtcNow.AddHours(2)), Is.Zero);
            Assert.That((await _service.ById(id)).IsActive, Is.False);
            await _service.Delete(id);
            Assert.That(Db.ClientEvents.Any(e => e.ClientId == id && e.Kind == "disconnect"), Is.True);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task ReleasedAddressesCanBeAssignedAgain(bool delete)
        {
            var grey = new GreyAddress { Address = delete ? "10.0.0.1" : "10.0.0.2" };
            var white = new WhiteAddress { Address = delete ? "192.0.2.1" : "192.0.2.2" };
            Db.AddRange(grey, white);
            await Db.SaveChangesAsync();
            var dto = new ClientDto { FullName = "Test", GreyAddressId = grey.Id, WhiteAddressId = white.Id };
            var id = (await _service.Create(dto)).Id.Value;
            var whiteMapper = new WhiteAddressMapper();
            var greyMapper = new GreyAddressMapper(whiteMapper);
            var network = new NetworkService(new SubnetMapper(greyMapper), greyMapper, whiteMapper);
            Assert.That((await network.GetFreeWhiteAddresses()).Any(w => w.Id == white.Id), Is.False);
            if (delete)
                await _service.Delete(id);
            else
                await _service.Update(new ClientUpdateDto { Id = id, FullName = "Test" });

            var old = await _service.ById(id);
            Assert.That(old.IsDeleted, Is.EqualTo(delete));
            Assert.That(old.GreyAddressId, Is.Null);
            Assert.That((await network.GetFreeWhiteAddresses()).Any(w => w.Id == white.Id), Is.True);
            var next = await _service.Create(dto);
            if (delete) await _service.Delete(id);
            Assert.That((await _service.ById(next.Id.Value)).WhiteAddressId, Is.EqualTo(white.Id));
        }

        [Test]
        public async Task Create()
        {
            var client = new ClientDto
            {
                FullName = "fullName"
            };

            var result = await _service.Create(client);

            Assert.That(result.Id, Is.Not.Null);
            var fromDb = await _repository.ById(result.Id.Value);

            Assert.That(client.FullName, Is.EqualTo(fromDb.FullName));
        }
    }
}
