using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Api.Client.Status;
using Db;
using Domain.Client;
using Domain.Tariff;
using LightBilling.Mapping;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LightBilling.NetworkSync;

public record RuleChange(int ClientId, string Rule, string Operation);
public record PreviewStatus(DateTimeOffset? CheckedAt, int Subscribers, bool Failed,
    DateTimeOffset? ChangedAt, IReadOnlyList<RuleChange> LastChanges)
{
    public string Mode => "preview";
}

public record NetworkRule(int ClientId, string Kind, string Address, string Translation,
    string Login, long? LimitBps);

public static class NetworkPlan
{
    // Match the CLI's eligibility, symmetric InputRate and 1 Mbps fallback.
    // WAN selection stays outside this logical preview until the site is configured.
    public static IEnumerable<NetworkRule> Rules(Client client, string grey, string white, int? inputRate)
    {
        if (client.IsDeleted || ClientMapper.CalculateClientStatus(client) != ClientStatus.Active ||
            string.IsNullOrWhiteSpace(grey) || string.IsNullOrWhiteSpace(white))
            yield break;

        grey = grey.Replace(" ", "");
        white = white.Replace(" ", "");
        yield return new(client.Id, "srcnat", grey, white, client.Login, null);
        yield return new(client.Id, "dstnat", white, grey, client.Login, null);
        yield return new(client.Id, "shaper", grey + "/32", null, client.Login, (inputRate ?? 1) * 1000000L);
    }

    public static RuleChange[] Compare(IEnumerable<NetworkRule> previous, IEnumerable<NetworkRule> current)
    {
        var before = previous.ToDictionary(r => (r.ClientId, r.Kind));
        var after = current.ToDictionary(r => (r.ClientId, r.Kind));
        return before.Keys.Union(after.Keys)
            .Where(k => before.GetValueOrDefault(k) != after.GetValueOrDefault(k))
            .Select(k => new RuleChange(k.ClientId, k.Kind,
                !before.ContainsKey(k) ? "add" : !after.ContainsKey(k) ? "remove" : "update"))
            .ToArray();
    }
}

public sealed class NetworkPreview(ILogger<NetworkPreview> logger) : BackgroundService
{
    private readonly SemaphoreSlim pending = new(0, 1);
    private volatile PreviewStatus status = new(null, 0, false, null, []);
    public PreviewStatus Status => status;

    public void RequestRefresh()
    {
        try { pending.Release(); }
        catch (SemaphoreFullException) { /* A refresh is already pending. */ }
    }

    protected override async Task ExecuteAsync(CancellationToken token)
    {
        NetworkRule[] previous = null;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var current = await ReadRules(token);
                var changes = previous == null ? Array.Empty<RuleChange>() : NetworkPlan.Compare(previous, current);
                var recovered = status.Failed;
                var now = DateTimeOffset.UtcNow;
                status = new(now, current.Length / 3, false,
                    changes.Length > 0 ? now : status.ChangedAt,
                    changes.Length > 0 ? changes : status.LastChanges);
                if (previous == null || changes.Length > 0 || recovered)
                    logger.LogInformation("Network preview only. Subscribers {Count}, rule changes {Changes}",
                        status.Subscribers, changes.Length);
                previous = current;
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                status = status with { Failed = true };
                logger.LogWarning("Network preview failed ({ErrorType}). Retrying.", ex.GetType().Name);
            }

            // Credit windows can change without writes. A restart always rebuilds the baseline.
            if (await pending.WaitAsync(TimeSpan.FromSeconds(status.Failed ? 5 : 60), token))
            {
                await Task.Delay(350, token);
                pending.Wait(0);
            }
        }
    }

    private static async Task<NetworkRule[]> ReadRules(CancellationToken token)
    {
        await using var db = new ApplicationDbContext();
        var rows = await db.Clients.AsNoTracking()
            .Where(c => !c.IsDeleted && c.IsActive && c.GreyAddress != null && c.GreyAddress.White != null)
            .Select(c => new
            {
                c.Id, c.Login, c.Balance, c.Credit, c.CreditValidFrom, c.CreditValidTo,
                Grey = c.GreyAddress.Address, White = c.GreyAddress.White.Address,
                Rate = c.JoinTariffs.Where(j => j.Tariff.Type == TariffType.Tariff)
                    .OrderBy(j => j.TariffId).Select(j => (int?)j.Tariff.InputRate).FirstOrDefault()
            }).ToListAsync(token);
        return rows.SelectMany(r => NetworkPlan.Rules(new Client
        {
            Id = r.Id, Login = r.Login, IsActive = true, Balance = r.Balance, Credit = r.Credit,
            CreditValidFrom = r.CreditValidFrom, CreditValidTo = r.CreditValidTo
        }, r.Grey, r.White, r.Rate)).ToArray();
    }
}
