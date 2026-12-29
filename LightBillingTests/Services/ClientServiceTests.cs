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
