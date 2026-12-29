using LightBilling.Mapping;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Api.Requests;
using Api.Responses;
using Api.User;
using Db;
using Domain.User;
using LightBilling.Interfaces;
using Microsoft.Extensions.Logging;

namespace LightBilling.Services
{
    public class SystemUserService : ISystemUserService
    {
        private readonly ILogger<SystemUserService> _logger;
        private readonly SystemUserMapper _mapper;

        public SystemUserService(ILogger<SystemUserService> logger,  SystemUserMapper mapper)
        {
            _logger = logger;
            _mapper = mapper;
        }

        public Task<PageResponse<SystemUserDto>> GetPage(PageRequest<SystemUserFilter> request)
        {
            _logger.LogDebug(nameof(GetPage) + " request: {@request}", request);
            using (var db = new ApplicationDbContext())
            {
                var total = db.SystemUsers.Count();
                var dbResult = db.SystemUsers.Skip(request.Skip).Take(request.Limit);

                var result = new PageResponse<SystemUserDto>
                {
                    Data = _mapper.ToDto(dbResult),
                    Total = total
                };

                return Task.FromResult(result);
            }
        }

        public async Task<SystemUserDto> CreateUser(SystemUserDto request)
        {
            var domain = _mapper.ToEntity(request);

            using (var db = new ApplicationDbContext())
            {
                var result = await db.SystemUsers.AddAsync(domain);
                await db.SaveChangesAsync();

                return _mapper.ToDto(result.Entity);
            }
        }
    }
}
