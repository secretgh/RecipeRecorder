using System.Runtime.InteropServices.WindowsRuntime;
using RecipeRecorder.Application.Interfaces;
using RecipeRecorder.Application.Services;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace RecipeRecorder.Maui;

/// <summary>Reads recipe photos with the OCR engine built into Windows. Free, offline, no key.</summary>
public class WindowsPhotoTextRecognizer : IPhotoTextRecognizer
{
    public async Task<PhotoTextResult> RecognizeAsync(byte[] image, string? contentType = null, CancellationToken ct = default)
    {
        try
        {
            var engine = OcrEngine.TryCreateFromUserProfileLanguages()
                         ?? OcrEngine.TryCreateFromLanguage(new Language("en-US"));
            if (engine == null)
                return PhotoTextResult.Fail("Windows has no text recognition language installed. Add one in Settings > Time & language.");

            using var stream = new InMemoryRandomAccessStream();
            await stream.WriteAsync(image.AsBuffer());
            stream.Seek(0);

            var decoder = await BitmapDecoder.CreateAsync(stream);
            using var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            // The engine has a maximum image size. Large photos are scaled down to fit.
            var max = (int)OcrEngine.MaxImageDimension;
            SoftwareBitmap source = bitmap;
            if (bitmap.PixelWidth > max || bitmap.PixelHeight > max)
            {
                var ratio = Math.Min((double)max / bitmap.PixelWidth, (double)max / bitmap.PixelHeight);
                var transform = new BitmapTransform
                {
                    ScaledWidth = (uint)(bitmap.PixelWidth * ratio),
                    ScaledHeight = (uint)(bitmap.PixelHeight * ratio)
                };
                source = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied, transform,
                    ExifOrientationMode.RespectExifOrientation, ColorManagementMode.DoNotColorManage);
            }

            var result = await engine.RecognizeAsync(source);
            // Word heights tell titles (large text) from body text.
            var text = OcrLayout.ToText(result.Lines
                .Select(l => new RecipeRecorder.Application.Services.OcrLine(l.Text, l.Words.Count == 0 ? 0 : l.Words.Max(w => w.BoundingRect.Height)))
                .ToList());

            return string.IsNullOrWhiteSpace(text)
                ? PhotoTextResult.Fail("No text was found in the photo. Try a sharper, well-lit photo of printed text.")
                : PhotoTextResult.Ok(text);
        }
        catch (Exception ex)
        {
            return PhotoTextResult.Fail($"The photo could not be read: {ex.Message}");
        }
    }
}
