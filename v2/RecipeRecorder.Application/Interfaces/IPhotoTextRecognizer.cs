namespace RecipeRecorder.Application.Interfaces
{
    /// <summary>Text read from a recipe photo, or the reason it could not be read.</summary>
    public class PhotoTextResult
    {
        public string Text { get; set; } = "";
        public string? Error { get; set; }
        public bool Success => Error == null;

        public static PhotoTextResult Ok(string text) => new() { Text = text };
        public static PhotoTextResult Fail(string error) => new() { Error = error };
    }

    /// <summary>
    /// Reads the printed text in a photo (OCR). Implemented per host, with free engines that need no key:
    /// Google ML Kit on Android, Windows OCR on Windows, and Tesseract.js in the browser.
    /// </summary>
    public interface IPhotoTextRecognizer
    {
        /// <summary>Reads text from encoded image bytes (JPEG or PNG). Never throws; errors are in the result.</summary>
        Task<PhotoTextResult> RecognizeAsync(byte[] image, string? contentType = null, CancellationToken ct = default);
    }

    /// <summary>
    /// Takes or picks photos with the device camera and gallery. Only the MAUI host registers it.
    /// The web app uses a file input instead, which offers the camera on phone browsers.
    /// </summary>
    public interface IPhotoCapture
    {
        bool IsCameraAvailable { get; }

        /// <summary>Opens the camera. Returns null when the user cancels.</summary>
        Task<byte[]?> TakePhotoAsync();

        /// <summary>Opens the gallery so the user can pick one or more photos. Returns an empty list when cancelled.</summary>
        Task<List<byte[]>> PickPhotosAsync();
    }
}
