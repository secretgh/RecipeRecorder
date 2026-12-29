using Microsoft.JSInterop;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;

namespace RecipeRecorder.SharedComponents.Services;

/// <summary>
/// Browser OCR with Tesseract.js (see <c>Web/wwwroot/js/recipeOcr.js</c>). Free and needs no key,
/// but downloads the engine and English language data from a CDN the first time it runs.
/// Registered by the web host only.
/// </summary>
public class WebPhotoTextRecognizer : IPhotoTextRecognizer
{
    private readonly IJSRuntime _js;

    public WebPhotoTextRecognizer(IJSRuntime js)
    {
        _js = js;
    }

    public async Task<PhotoTextResult> RecognizeAsync(byte[] image, string? contentType = null, CancellationToken ct = default)
    {
        try
        {
            using var stream = new MemoryStream(image);
            using var reference = new DotNetStreamReference(stream);
            var lines = await _js.InvokeAsync<List<OcrLine>>("recipeOcr.recognize", ct, reference, contentType ?? "image/jpeg");
            var text = OcrLayout.ToText(lines);
            return string.IsNullOrWhiteSpace(text)
                ? PhotoTextResult.Fail("No text was found in the photo. Try a sharper, well-lit photo of printed text.")
                : PhotoTextResult.Ok(text);
        }
        catch (OperationCanceledException)
        {
            return PhotoTextResult.Fail("Cancelled.");
        }
        catch (Exception ex)
        {
            return PhotoTextResult.Fail($"The photo could not be read: {ex.Message}");
        }
    }
}
