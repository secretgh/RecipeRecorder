using Microsoft.AspNetCore.Mvc;
using RecipeRecorder.Application.Interfaces;

namespace RecipeRecorder.API.Controllers;

[ApiController]
[Route("api/import")]
public class ImportController : ControllerBase
{
    private readonly IRecipeImportService _importService;

    public ImportController(IRecipeImportService importService)
    {
        _importService = importService;
    }

    /// <summary>
    /// Fetches the given URL server-side, extracts Schema.org Recipe structured
    /// data, and returns a pre-filled RecipeDto.
    /// Falls back to returning extracted page text when no structured data is found.
    /// </summary>
    [HttpPost("url")]
    public async Task<IActionResult> ImportFromUrl(
        [FromBody] ImportUrlRequest request,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Url))
            return BadRequest("A URL is required.");

        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            return BadRequest("The URL must be a valid http or https address.");

        var result = await _importService.ImportFromUrlAsync(request.Url, ct);
        return Ok(result);
    }
}

/// <summary>Request body for POST api/import/url.</summary>
public record ImportUrlRequest(string Url);
