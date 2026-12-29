using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using Db;
using Domain.Client;
using Domain.Network;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NetworkUtils.Configs;
using NetworkUtils.Utils;
using tik4net;
using tik4net.Objects;
using tik4net.Objects.Ip.Firewall;

namespace NetworkUtils.Services
{
    public class NatConfigService
    {
        private readonly ILogger<NatConfigService> _logger;
        private readonly RouterConfig _routerConfig;
        private readonly RouterUtils _routerUtils;
        private const string SrcNatChain = "srcnat";
        private const string DstNatChain = "dstnat";
        private const string SrcNatAction = "src-nat";
        private const string DstNatAction = "dst-nat";
        private readonly string WanInterface = Required("NAT_WAN");
        private readonly string WanInterfaceNew = Required("NAT_WAN_NEW");

        private readonly string[] newPrefixes = Required("NAT_NEW_PREFIXES").Split(',');
        private readonly string oldPrefix = Required("NAT_OLD_PREFIX");

        private static string Required(string name)
        {
            var value = System.Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value))
                throw new System.InvalidOperationException("Set " + name);
            return value;
        }

        public NatConfigService(ILogger<NatConfigService> logger, IOptionsMonitor<RouterConfig> routerConfig)
        {
            _logger = logger;
            _routerConfig = routerConfig.CurrentValue;
            _routerUtils = new RouterUtils(logger);
        }

        public void Generate()
        {
            _logger.LogDebug("#Start nat config generator");
            using (var db = new ApplicationDbContext())
            {
                var activeClients = ClientUtils.GetActiveClients(db);

                // foreach (var client in activeClients)
                // {
                //     _logger.LogDebug($"activeClient - {client.Login}, grey - {client.GreyAddress.Address}, white - {client.GreyAddress.White.Address}");
                // }

                var allGrey = activeClients.Select(x => x.GreyAddress)
                    .ToImmutableHashSet();

                using (var connection = ConnectionFactory.CreateConnection(TikConnectionType.Api))
                {
                    connection.OnReadRow += _routerUtils.Connection_OnReadRow; // logging commands to cosole
                    connection.OnWriteRow += _routerUtils.Connection_OnWriteRow; // logging commands to cosole
                    connection.Open(_routerConfig.Host, _routerConfig.Username, _routerConfig.Password);
                    var natRules = connection.LoadAll<FirewallNat>()
                        .ToList();
                    RemoveNotActualRules(natRules, allGrey, connection);
                    AddNewRules(activeClients, natRules, connection);
                }
            }

            _logger.LogDebug("#End nat config generator");
        }

        private void AddNewRules(List<Client> activeClients, List<FirewallNat> natRules, ITikConnection connection)
        {
            var cmd = connection.CreateCommand("/ip/firewall/mangle/getall");
            var response = cmd.ExecuteList();

            // var mangleRules = response.Select(sentence => new
            // {
            //     SrcAddress = sentence.GetResponseField("src-address"),
            //     Action = sentence.GetResponseField("action"),
            //     NewRoutingMark = sentence.GetResponseField("new-routing-mark")
            // }).ToList();

            foreach (var client in activeClients)
            {
                var grey = client.GreyAddress.Address.Replace(" ", string.Empty);
                var white = client.GreyAddress.White.Address.Replace(" ", string.Empty);
                var login = "\"" + client.Login + "\"";

                // _logger.LogDebug($"AddNewRules - login {login}, grey - {grey}, white - {white}");

                var wanInterface = WanInterface;
                if (newPrefixes.Any(prefix => white.Contains(prefix)))
                {
                    wanInterface = WanInterfaceNew;
                }

                var srcRule = natRules
                    .Where(rule => rule.Action == SrcNatAction)
                    .FirstOrDefault(rule => rule.ToAddresses == white && rule.SrcAddress == grey);


                if (srcRule == null)
                {
                    _logger.LogDebug("Need create src nat rule for login: {0}, grey {1}, white {2}, OutInterface {3}", client.Login, grey, white, wanInterface);
                    var rule = new FirewallNat
                    {
                        Chain = SrcNatChain,
                        Action = SrcNatAction,
                        OutInterface = wanInterface,
                        ToAddresses = white,
                        SrcAddress = grey,
                        Comment = login
                    };

                    connection.Save(rule);
                }

                var dstRule = natRules
                    .Where(rule => rule.Action == DstNatAction)
                    .FirstOrDefault(rule => rule.ToAddresses == grey && rule.DstAddress == white);

                if (dstRule == null)
                {
                    _logger.LogDebug("Need create dst nat rule for login: {0}, grey {1}, white {2}, InInterface {3}", client.Login, grey, white, wanInterface);
                    var rule = new FirewallNat
                    {
                        Chain = DstNatChain,
                        Action = DstNatAction,
                        InInterface = wanInterface,
                        ToAddresses = grey,
                        DstAddress = white,
                        Comment = login
                    };

                    connection.Save(rule);
                }

                // if (wanInterface == WanInterfaceNew)
                // {
                //     if (mangleRules.Any(x => x.SrcAddress == grey))
                //     {
                //         _logger.LogDebug($"Mangle rule already exists for grey = {grey}");
                //         continue;
                //     }
                //
                //     var commandRows = new[]
                //     {
                //         "/ip/firewall/mangle/add",
                //         "=chain=prerouting",
                //         "=action=mark-routing",
                //         $"=src-address={grey}",
                //         "=new-routing-mark=new-isp",
                //         "=passthrough=yes",
                //         "=comment=route via new ISP"
                //     };
                //
                //     _logger.LogDebug($"Need create mangle rule - command - {string.Join(" ", commandRows)}");
                //     connection.CallCommandSync(commandRows);
                // }
            }
        }

        private void RemoveNotActualRules(List<FirewallNat> natRules, ImmutableHashSet<GreyAddress> allGrey, ITikConnection connection)
        {
            var toRemoveDst = GetToRemoveDstRules(natRules, allGrey);
            var toRemoveSrc = ToRemoveSrcRules(natRules, allGrey);

            var toRemoveOld = GetToRemoveOldDstRules(natRules, allGrey);

            // foreach (var rule in toRemoveDst)
            // {
            //     _logger.LogDebug($"Need remove toRemoveDst rule - {rule.Comment} - {rule.DstAddress} - {rule.SrcAddress}");
            // }

            foreach (var rule in toRemoveDst.Concat(toRemoveSrc))
            {
                RemoveNatRule(connection, rule);
            }
        }

        private List<FirewallNat> GetToRemoveOldDstRules(List<FirewallNat> natRules, ImmutableHashSet<GreyAddress> allGrey)
        {
            return natRules
                .Where(rule => !rule.Comment.Contains("iddqd"))
                // .Where(rule => rule.Action == DstNatAction)
                .Where(rule => rule.ToAddresses.Contains(oldPrefix))
                .ToList();
        }

        private static List<FirewallNat> ToRemoveSrcRules(List<FirewallNat> natRules, ImmutableHashSet<GreyAddress> allGrey)
        {
            return natRules
                .Where(rule => !rule.Comment.Contains("iddqd"))
                .Where(rule => rule.Action == SrcNatAction)
                .Where(rule => allGrey.All(address => address.Address != rule.SrcAddress))
                .ToList();
        }

        private static List<FirewallNat> GetToRemoveDstRules(List<FirewallNat> natRules, ImmutableHashSet<GreyAddress> allGrey)
        {
            return natRules
                .Where(rule => !rule.Comment.Contains("iddqd"))
                .Where(rule => rule.Action == DstNatAction)
                .Where(rule => allGrey.All(x => x.Address != rule.ToAddresses))
                .ToList();
        }

        private void RemoveNatRule(ITikConnection connection, FirewallNat rule)
        {
            _logger.LogDebug("rule with coment: {0}, action {1}, ToAddresses: {2} will be removed", rule.Comment, rule.Action, rule.ToAddresses);
            // WriteLine("Fake remove");
            connection.Delete(rule);
        }
    }
}