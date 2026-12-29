using System.Collections.Immutable;
using System.Linq;
using Db;
using Domain.Tariff;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkUtils.Configs;
using NetworkUtils.Utils;
using tik4net;
using tik4net.Objects;
using tik4net.Objects.Queue;
using static System.Console;

namespace NetworkUtils.Services
{
    public class ShaperConfigService
    {
        private readonly ILogger<ShaperConfigService> _logger;
        private readonly RouterConfig _routerConfig;

        public ShaperConfigService(ILogger<ShaperConfigService> logger, IOptionsMonitor<RouterConfig> routerConfig)
        {
            _logger = logger;
            _routerConfig = routerConfig.CurrentValue;
        }

        public void Generate()
        {
            using (var db = new ApplicationDbContext())
            {
                var activeClients = ClientUtils.GetActiveClients(db);
                var clientsData = activeClients.Select(client =>
                    {
                        //TODO
                        var tariff = client.JoinTariffs
                            .Select(jt => jt.Tariff)
                            .FirstOrDefault(t => t.Type.Equals(TariffType.Tariff));

                        var speed = tariff?.InputRate ?? 1;
                        return (Address: client.GreyAddress.Address, Speed: speed, Login: client.Login);
                    })
                    .ToImmutableHashSet();

                var setup = new TikConnectionSetup(_routerConfig.Host, _routerConfig.Username, _routerConfig.Password);
                using (var connection = setup.CreateUnopened(TikConnectionType.Api))
                {
                    setup.Open(connection);
                    var shaperRules = connection.LoadAll<QueueSimple>()
                        .ToList();

                    var toRemove = shaperRules
                        .Where(rule => !clientsData.Any(clientData => CreateRawAddress(clientData) == rule.Target.RawValue
                                                                      && CreateRawSpeed(clientData.Speed) == rule.MaxLimit.RawValue));

                    foreach (var item in toRemove)
                    {
                        RemoveShaperRule(connection, item);
                    }

                    foreach (var clientData in clientsData)
                    {
                        var shaperRule = shaperRules.FirstOrDefault(rule => rule.Target.RawValue == CreateRawAddress(clientData)
                                                                            && CreateRawSpeed(clientData.Speed) == rule.MaxLimit.RawValue);

                        if (shaperRule == null)
                        {
                            _logger.LogDebug("Need create rule for login: {0}, grey {1}, speed {2}M",
                                clientData.Login, clientData.Address, clientData.Speed);
                            var rule = new QueueSimple
                            {
                                MaxLimit = TikField<TikRatePair?>.FromWire(CreateRawSpeed(clientData.Speed)),
                                Name = clientData.Login,
                                Queue = "default/default",
                                Target = TikField<TikValueList<string>>.FromWire(CreateRawAddress(clientData))
                            };
                            connection.Save(rule);
                        }
                    }
                }

                // WriteLine($"add max-limit={speed}M/{speed}M name=\"{c.Login}\" queue=default/default target={grey}");
            }

            WriteLine("#End shaper config generator");
        }

        private static string CreateRawAddress((string Address, int Speed, string Login) clientData)
        {
            return clientData.Address + "/32";
        }

        private static string CreateRawSpeed(int speed)
        {
            var routerFormat = speed * 1000000L;
            return $"{routerFormat}/{routerFormat}";
        }

        private void RemoveShaperRule(ITikConnection connection, QueueSimple rule)
        {
            _logger.LogDebug("rule with coment: {0}, Target {1}, MaxLimit: {2} will be removed", rule.Comment, rule.Target.RawValue, rule.MaxLimit.RawValue);
            connection.Delete(rule);
        }
    }
}
