using System.Linq;
using System.Threading.Tasks;
using Db;
using LightBilling.NetworkSync;
using LightBilling.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LightBilling.Controllers;

[ApiController]
[Route("api/Client/{id:int}")]
public class ClientHistoryController(NetworkPreview preview) : ControllerBase
{
    [HttpGet("history")]
    public async Task<IActionResult> History(int id)
    {
        await using var db = new ApplicationDbContext();
        if (!await db.Clients.AnyAsync(c => c.Id == id)) return NotFound();
        var events = await db.ClientEvents.Where(e => e.ClientId == id)
            .OrderByDescending(e => e.Id).Select(e => new { e.Id, e.Kind, e.At, e.Detail, e.ResumeAt }).ToListAsync();
        var payments = await db.Payments.Where(p => p.ClientId == id)
            .OrderByDescending(p => p.DateTime).ThenByDescending(p => p.Id)
            .Select(p => new { p.Id, p.DateTime, p.Amount, p.Comment, p.Type }).ToListAsync();
        return Ok(new { events, payments });
    }

    public record Note(string Text);

    [HttpPost("notes")]
    public async Task<IActionResult> AddNote(int id, [FromBody] Note note)
    {
        if (string.IsNullOrWhiteSpace(note.Text) || note.Text.Length > 2000) return BadRequest();
        await using var db = new ApplicationDbContext();
        if (!await db.Clients.AnyAsync(c => c.Id == id && !c.IsDeleted)) return NotFound();
        ClientJournal.Log(db, id, "note", note.Text.Trim());
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("access")]
    public async Task<IActionResult> Access(int id, [FromBody] ClientJournal.ActionRequest request)
    {
        await using var db = new ApplicationDbContext();
        await ClientJournal.Apply(db, id, request);
        preview.RequestRefresh();
        return NoContent();
    }
}
