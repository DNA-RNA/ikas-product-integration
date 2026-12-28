using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MultiSiteIkas.Data.Entities;
using MultiSiteIkas.Data.Interfaces;

namespace MultiSiteIkas.API.Controllers;

[ApiController]
[Route("api/notifications")]
[Authorize]
public class NotificationsController(
    INotificationRepository notifications,
    INotificationRuleRepository rules) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMine(
        [FromQuery] bool unreadOnly = false,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var items = await notifications.GetForUserAsync(userId.Value, unreadOnly, limit, ct);
        return Ok(items);
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCount(CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var count = await notifications.GetUnreadCountAsync(userId.Value, ct);
        return Ok(new { count });
    }

    [HttpPatch("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var updated = await notifications.MarkReadAsync(id, userId.Value, ct);
        return updated ? NoContent() : NotFound();
    }

    [HttpPatch("read-all")]
    public async Task<IActionResult> MarkAllRead(CancellationToken ct)
    {
        var userId = CurrentUserId();
        if (userId is null) return Unauthorized();

        var count = await notifications.MarkAllReadAsync(userId.Value, ct);
        return Ok(new { marked = count });
    }

    // ── Rules ────────────────────────────────────────────────────────────────

    [HttpGet("rules")]
    [Authorize(Roles = "admin,supplier,merchant")]
    public async Task<IActionResult> GetRules(CancellationToken ct)
    {
        var all = await rules.GetAllAsync(ct);
        return Ok(all);
    }

    public sealed record UpsertRuleRequest(long? CompanyId, string Type, string ThresholdJson, bool Enabled);

    [HttpPost("rules")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> CreateRule([FromBody] UpsertRuleRequest req, CancellationToken ct)
    {
        if (req.Type is not ("price_change" or "product_deleted" or "transfer_failed"))
            return BadRequest(new { message = "type price_change|product_deleted|transfer_failed olmalı" });

        var id = await rules.InsertAsync(new NotificationRule
        {
            CompanyId     = req.CompanyId,
            Type          = req.Type,
            ThresholdJson = string.IsNullOrWhiteSpace(req.ThresholdJson) ? "{}" : req.ThresholdJson,
            Enabled       = req.Enabled
        }, ct);

        return Ok(new { id });
    }

    [HttpPut("rules/{id:long}")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> UpdateRule(long id, [FromBody] UpsertRuleRequest req, CancellationToken ct)
    {
        var existing = await rules.GetByIdAsync(id, ct);
        if (existing is null) return NotFound();

        existing.CompanyId     = req.CompanyId;
        existing.Type          = req.Type;
        existing.ThresholdJson = string.IsNullOrWhiteSpace(req.ThresholdJson) ? "{}" : req.ThresholdJson;
        existing.Enabled       = req.Enabled;

        var ok = await rules.UpdateAsync(existing, ct);
        return ok ? NoContent() : NotFound();
    }

    [HttpDelete("rules/{id:long}")]
    [Authorize(Roles = "admin")]
    public async Task<IActionResult> DeleteRule(long id, CancellationToken ct)
    {
        var ok = await rules.DeleteAsync(id, ct);
        return ok ? NoContent() : NotFound();
    }

    private long? CurrentUserId()
    {
        var sub = User.FindFirst(ClaimTypes.NameIdentifier)?.Value
               ?? User.FindFirst("sub")?.Value;
        return long.TryParse(sub, out var id) ? id : null;
    }
}
