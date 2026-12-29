using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Db;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace LightBilling.Services;

public sealed class AddressConflict(string message) : Exception(message);

public record IpEntry(string Pool, int Id, string Address, string Peer, string Subnet,
    int? ClientId, string Login, bool Deleted, string Reservation, string[] Issues)
{
    public string Status => Issues.Length > 0 ? "problem" :
        Reservation != null ? "reserved" : ClientId != null ? "used" : "free";
}

public static class IpPool
{
    // All billing writers take the same transaction-scoped lock before reading either pool.
    public static async Task<IDbContextTransaction> BeginChange(ApplicationDbContext db)
    {
        var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(84171, 1)");
        return transaction;
    }

    private static string Normalize(string address)
    {
        var value = address?.Trim();
        if (value == null || value.Split('.').Length != 4 ||
            !IPAddress.TryParse(value, out var ip) || ip.ToString() != value)
            return null;
        return value;
    }

    public static async Task<List<IpEntry>> Read(ApplicationDbContext db)
    {
        var grey = await db.GreyAddresses.Select(g => new
        {
            g.Id, g.Address, g.ClientId, g.Reservation, SubnetId = EF.Property<int?>(g, "SubnetId")
        }).ToListAsync();
        var white = await db.WhiteAddresses.Select(w => new
        {
            w.Id, w.Address, w.GrayAddressId, w.Reservation
        }).ToListAsync();
        var clients = await db.Clients.Where(c => c.GreyAddressId != null)
            .Select(c => new { c.Id, c.Login, c.IsDeleted, c.GreyAddressId })
            .ToDictionaryAsync(c => c.GreyAddressId.Value);
        var nets = await db.Subnets.ToDictionaryAsync(s => s.Id, s => s.Net + "/" + s.Mask);
        var duplicates = grey.Select(g => g.Address).Concat(white.Select(w => w.Address))
            .Select(Normalize).Where(v => v != null).GroupBy(v => v)
            .Where(group => group.Count() > 1).Select(group => group.Key).ToHashSet();
        var byGrey = white.Where(w => w.GrayAddressId != null).ToDictionary(w => w.GrayAddressId.Value);
        var seen = new HashSet<int>();
        var rows = new List<IpEntry>(grey.Count + white.Count);

        void Add(string pool, int id, string address, string peer, string subnet, int? greyId,
            string reservation, List<string> errors)
        {
            var client = greyId.HasValue ? clients.GetValueOrDefault(greyId.Value) : null;
            var issues = new List<string>(errors);
            var normalized = Normalize(address);
            if (normalized == null) issues.Add("invalid");
            else if (duplicates.Contains(normalized)) issues.Add("duplicate");
            if (client?.IsDeleted == true) issues.Add("deleted");
            if (reservation != null && (client != null || peer != null)) issues.Add("reservedLink");
            rows.Add(new(pool, id, normalized ?? address, peer, subnet, client?.Id, client?.Login,
                client?.IsDeleted == true, reservation, issues.ToArray()));
        }

        foreach (var g in grey)
        {
            var client = clients.GetValueOrDefault(g.Id);
            var w = byGrey.GetValueOrDefault(g.Id);
            var subnet = g.SubnetId.HasValue ? nets.GetValueOrDefault(g.SubnetId.Value) : null;
            var errors = new List<string>();
            if (g.ClientId != null && g.ClientId != client?.Id) errors.Add("owner");
            if (w != null && client == null) errors.Add("orphan");
            Add("grey", g.Id, g.Address, w?.Address, subnet, g.Id, g.Reservation, errors);
            if (w == null) continue;
            seen.Add(w.Id);
            Add("white", w.Id, w.Address, g.Address, subnet, g.Id, w.Reservation, errors);
        }
        foreach (var w in white.Where(w => !seen.Contains(w.Id)))
            Add("white", w.Id, w.Address, null, null, null, w.Reservation,
                w.GrayAddressId.HasValue ? ["orphan"] : []);
        return rows;
    }

    public static async Task CheckAssignment(ApplicationDbContext db, int? grey, int? white, int? oldGrey)
    {
        if (grey == null && white != null)
            throw new AddressConflict("Сначала выберите серый IP.");
        if (grey == null) return;
        var rows = await Read(db);
        if (grey != oldGrey && !rows.Any(r => r.Pool == "grey" && r.Id == grey && r.Status == "free"))
            throw new AddressConflict("Серый IP недоступен. Обновите список адресов.");
        if (white != null && !rows.Any(r => r.Pool == "white" && r.Id == white && r.Status == "free")
            && !(oldGrey.HasValue && await db.WhiteAddresses.AnyAsync(w => w.Id == white && w.GrayAddressId == oldGrey)))
            throw new AddressConflict("Белый IP недоступен. Обновите список адресов.");
    }

    public static async Task Reserve(ApplicationDbContext db, string pool, int id, string note, string previous)
    {
        await using var tx = await BeginChange(db);
        var row = (await Read(db)).SingleOrDefault(r => r.Pool == pool && r.Id == id);
        if (row == null || row.Reservation != previous || (note != null && row.Status != "free")
            || (note == null && row.Reservation == null))
            throw new AddressConflict("Статус адреса изменился. Обновите список.");
        if (pool == "white") (await db.WhiteAddresses.FindAsync(id)).Reservation = note;
        else (await db.GreyAddresses.FindAsync(id)).Reservation = note;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }
}
