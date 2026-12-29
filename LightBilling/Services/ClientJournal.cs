using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Db;
using Domain.Client;
using LightBilling.Extensions;
using LightBilling.NetworkSync;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace LightBilling.Services;

public static class ClientJournal
{
    public record Snapshot(bool Active, string Tariffs, string Addresses, double Credit, DateTime? From, DateTime? To);

    public static async Task<Snapshot> Read(ApplicationDbContext db, int id)
    {
        var c = await db.Clients.AsNoTracking().Where(x => x.Id == id).Select(x => new
        {
            x.IsActive, x.Credit, x.CreditValidFrom, x.CreditValidTo,
            Grey = x.GreyAddress.Address, White = x.GreyAddress.White.Address,
            Tariffs = x.JoinTariffs.OrderBy(j => j.TariffId).Select(j => j.Tariff.Name + " (#" + j.TariffId + ")").ToList()
        }).SingleAsync();
        return new(c.IsActive, string.Join(", ", c.Tariffs),
            c.Grey == null ? "" : $"Серый {c.Grey.Trim()} · Белый {c.White?.Trim() ?? "—"}",
            c.Credit, c.CreditValidFrom, c.CreditValidTo);
    }

    public static void Log(ApplicationDbContext db, int id, string kind, string detail, DateTimeOffset? resume = null) =>
        db.ClientEvents.Add(new ClientEvent { ClientId = id, Kind = kind, Detail = detail, ResumeAt = resume });

    public static async Task<int> Version(ApplicationDbContext db, int id) => await db.ClientEvents
        .Where(e => e.ClientId == id && e.Kind != "note").Select(e => (int?)e.Id).MaxAsync() ?? 0;

    public static async Task CancelResume(ApplicationDbContext db, int id)
    {
        foreach (var e in await db.ClientEvents.Where(e => e.ClientId == id && e.ResumeAt != null).ToListAsync())
            e.ResumeAt = null;
    }

    public static async Task Record(ApplicationDbContext db, int id, Snapshot before, bool deleted = false)
    {
        var after = await Read(db, id);
        if (before == null) Log(db, id, "connect", "Карточка создана");
        if (deleted)
        {
            await CancelResume(db, id);
            Log(db, id, "disconnect", "Абонент удалён");
        }
        else if (before?.Active != after.Active && (before != null || !after.Active))
        {
            await CancelResume(db, id);
            Log(db, id, "block", after.Active ? "Разблокирован вручную" : "Заблокирован вручную");
        }
        void Change(string kind, string oldValue, string newValue)
        {
            if ((oldValue ?? "") == newValue) return;
            Log(db, id, kind, (string.IsNullOrEmpty(oldValue) ? "—" : oldValue) + " → " +
                (string.IsNullOrEmpty(newValue) ? "—" : newValue));
        }
        Change("ip", before?.Addresses, after.Addresses);
        Change("tariff", before?.Tariffs, after.Tariffs);
        if (before != null && (before.Credit != after.Credit || before.From != after.From || before.To != after.To))
            Log(db, id, "credit", $"Кредит изменён вручную · {after.Credit:0.##} ₽ · {after.From:dd.MM.yyyy HH:mm} — {after.To:dd.MM.yyyy HH:mm}");
        await db.SaveChangesAsync();
    }

    public record ActionRequest(string Action, int Version, DateTimeOffset? Until = null, double? Amount = null,
        bool Replace = false);

    public static async Task Apply(ApplicationDbContext db, int id, ActionRequest request)
    {
        await using var tx = await IpPool.BeginChange(db);
        var client = await db.Clients.SingleOrDefaultAsync(c => c.Id == id && !c.IsDeleted)
            ?? throw new InternalExceptions.NotFoundException(id.ToString());
        if (request.Version != await Version(db, id))
            throw new AddressConflict("Карточка изменилась. Откройте её заново.");
        var now = DateTime.Now;
        if (request.Action == "pause")
        {
            if (!client.IsActive || request.Until is not { } until || until <= DateTimeOffset.UtcNow)
                throw new AddressConflict("Для активного абонента выберите будущую дату.");
            client.IsActive = false;
            Log(db, id, "block", $"Временная блокировка до {until.LocalDateTime:dd.MM.yyyy HH:mm}", until.ToUniversalTime());
        }
        else if (request.Action is "resume" or "permanent")
        {
            if (!await db.ClientEvents.AnyAsync(e => e.ClientId == id && e.ResumeAt != null))
                throw new AddressConflict("Временная блокировка уже завершена.");
            await CancelResume(db, id);
            client.IsActive = request.Action == "resume";
            Log(db, id, "block", client.IsActive ? "Досрочная разблокировка" : "Блокировка продлена бессрочно");
        }
        else
        {
            var end = request.Action switch
            {
                "day" => now.AddDays(1),
                "month" => new DateTime(now.Year, now.Month, 1).AddMonths(1).AddSeconds(-1),
                "manual" => request.Until?.LocalDateTime ?? now,
                _ => throw new AddressConflict("Неизвестная операция.")
            };
            var amount = request.Action == "manual" ? request.Amount ?? 0 : -client.Balance;
            if (end <= now || amount <= 0 || !double.IsFinite(amount))
                throw new AddressConflict("Укажите положительную сумму и будущий срок. Для быстрого платежа нужен долг.");
            if (!request.Replace && client.Credit > 0 && client.CreditValidTo >= now)
                throw new AddressConflict("Уже есть кредит. Подтвердите его замену.");
            client.Credit = amount;
            client.CreditValidFrom = now;
            client.CreditValidTo = end;
            Log(db, id, "credit", $"Обещанный платёж · {amount:0.##} ₽ до {end:dd.MM.yyyy HH:mm}");
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public static async Task<int> ResumeDue(ApplicationDbContext db, DateTimeOffset now)
    {
        if (!await db.ClientEvents.AnyAsync(e => e.ResumeAt <= now)) return 0;
        await using var tx = await IpPool.BeginChange(db);
        var due = await db.ClientEvents.Where(e => e.ResumeAt <= now).ToListAsync();
        foreach (var e in due)
        {
            e.ResumeAt = null;
            var client = await db.Clients.FindAsync(e.ClientId);
            if (client == null || client.IsDeleted || client.IsActive) continue;
            client.IsActive = true;
            Log(db, client.Id, "block", "Автоматическая разблокировка");
        }
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return due.Count;
    }
}

public sealed class ResumeWorker(NetworkPreview preview, ILogger<ResumeWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                await using var db = new ApplicationDbContext();
                if (await ClientJournal.ResumeDue(db, DateTimeOffset.UtcNow) > 0) preview.RequestRefresh();
            }
            catch (Exception ex) when (!token.IsCancellationRequested)
            {
                logger.LogError(ex, "Unable to resume subscribers");
            }
        } while (await timer.WaitForNextTickAsync(token));
    }
}
