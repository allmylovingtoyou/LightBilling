using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using Db;
using LightBilling.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LightBilling.Controllers;

[ApiController]
[Route("api/Network/Addresses")]
public class IpPoolController : ControllerBase
{
    [HttpGet]
    public async Task<List<IpEntry>> List()
    {
        await using var db = new ApplicationDbContext();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var rows = await IpPool.Read(db);
        await tx.CommitAsync();
        return rows;
    }

    public record Reservation(string Note, string Previous);

    [HttpPut("{pool}/{id:int}/reservation")]
    public async Task<IActionResult> Change(string pool, int id, [FromBody] Reservation request)
    {
        var note = request.Note?.Trim();
        if (pool is not ("grey" or "white") || note is { Length: 0 or > 200 } ||
            (note == null) == (request.Previous == null))
            return BadRequest();
        await using var db = new ApplicationDbContext();
        await IpPool.Reserve(db, pool, id, note, request.Previous);
        return NoContent();
    }
}
