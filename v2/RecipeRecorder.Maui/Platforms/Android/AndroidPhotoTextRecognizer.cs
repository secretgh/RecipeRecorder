using Android.Gms.Tasks;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using Xamarin.Google.MLKit.Vision.Common;
using Xamarin.Google.MLKit.Vision.Text;
using Xamarin.Google.MLKit.Vision.Text.Latin;

namespace RecipeRecorder.Maui;

/// <summary>
/// Reads recipe photos with Google ML Kit text recognition. It runs on the phone, needs no key or
/// connection, and the Latin-script model is bundled in the app.
/// </summary>
public class AndroidPhotoTextRecognizer : IPhotoTextRecognizer
{
    public async Task<PhotoTextResult> RecognizeAsync(byte[] image, string? contentType = null, System.Threading.CancellationToken ct = default)
    {
        // InputImage.FromFilePath reads the EXIF rotation, which camera photos rely on.
        var path = Path.Combine(FileSystem.CacheDirectory, $"ocr-{Guid.NewGuid():N}.jpg");
        try
        {
            await File.WriteAllBytesAsync(path, image, ct);

            var context = Android.App.Application.Context;
            using var input = InputImage.FromFilePath(context, Android.Net.Uri.FromFile(new Java.IO.File(path))!);
            using var recognizer = TextRecognition.GetClient(TextRecognizerOptions.DefaultOptions);

            var result = await ToTask(recognizer.Process(input));
            var recognized = result as Xamarin.Google.MLKit.Vision.Text.Text;

            // Line heights tell titles (large text) from body text.
            var lines = new List<OcrLine>();
            foreach (var block in recognized?.TextBlocks ?? new List<Xamarin.Google.MLKit.Vision.Text.Text.TextBlock>())
                foreach (var line in block.Lines)
                    lines.Add(new OcrLine(line.Text, line.BoundingBox?.Height() ?? 0));

            var text = lines.Count > 0 ? OcrLayout.ToText(lines) : recognized?.GetText() ?? string.Empty;

            return string.IsNullOrWhiteSpace(text)
                ? PhotoTextResult.Fail("No text was found in the photo. Try a sharper, well-lit photo of printed text.")
                : PhotoTextResult.Ok(text);
        }
        catch (Exception ex)
        {
            return PhotoTextResult.Fail($"The photo could not be read: {ex.Message}");
        }
        finally
        {
            try { File.Delete(path); } catch { /* cache file, best effort */ }
        }
    }

    /// <summary>Bridges a Google Play services task to a .NET task.</summary>
    private static Task<Java.Lang.Object?> ToTask(Android.Gms.Tasks.Task task)
    {
        var source = new TaskCompletionSource<Java.Lang.Object?>();
        task.AddOnSuccessListener(new Listener(source));
        task.AddOnFailureListener(new Listener(source));
        return source.Task;
    }

    private sealed class Listener : Java.Lang.Object, IOnSuccessListener, IOnFailureListener
    {
        private readonly TaskCompletionSource<Java.Lang.Object?> _source;

        public Listener(TaskCompletionSource<Java.Lang.Object?> source) => _source = source;

        public void OnSuccess(Java.Lang.Object? result) => _source.TrySetResult(result);

        public void OnFailure(Java.Lang.Exception e) => _source.TrySetException(new InvalidOperationException(e.Message ?? "Text recognition failed."));
    }
}