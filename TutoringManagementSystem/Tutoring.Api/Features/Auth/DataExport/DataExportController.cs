using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Tutoring.Domain.Identity;

namespace Tutoring.Api.Features.Auth.DataExport;

[ApiController]
[Authorize]
[Route("api/auth/data-export")]
public sealed class DataExportController(ISender sender) : ControllerBase
{
    private static readonly JsonSerializerOptions ExportJsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true
    };

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        Response.Headers.CacheControl = "no-store";
        if (!Guid.TryParse(User.FindFirst("sub")?.Value, out var accountId) || accountId == Guid.Empty)
        {
            return Unauthorized();
        }

        var export = await sender.Send(new DataExportCommand(new UserAccountId(accountId)), cancellationToken);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(export, ExportJsonOptions);
        return File(bytes, "application/json", $"personal-data-{export.ExportedAtUtc:yyyyMMdd-HHmmss}.json");
    }
}
