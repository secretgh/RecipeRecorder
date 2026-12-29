using RecipeRecorder.Application.Interfaces;

namespace RecipeRecorder.Maui;

/// <summary>
/// Camera and gallery access through MAUI MediaPicker. Photos are read into memory, passed to the
/// text recognizer, and not kept.
/// </summary>
public class MauiPhotoCapture : IPhotoCapture
{
    public bool IsCameraAvailable => MediaPicker.Default.IsCaptureSupported;

    public Task<byte[]?> TakePhotoAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var file = await MediaPicker.Default.CapturePhotoAsync(new MediaPickerOptions { Title = "Photograph the recipe" });
        return file == null ? null : await ReadAsync(file);
    });

    /// <summary>
    /// Opens the gallery. The MAUI 9.0 MediaPicker picks one photo at a time, so this returns zero or one photo.
    /// Press the button again to add another page of a recipe.
    /// </summary>
    public Task<List<byte[]>> PickPhotosAsync() => MainThread.InvokeOnMainThreadAsync(async () =>
    {
        var file = await MediaPicker.Default.PickPhotoAsync(new MediaPickerOptions { Title = "Choose a recipe photo" });
        var result = new List<byte[]>();
        if (file != null) result.Add((await ReadAsync(file))!);
        return result;
    });
    private static async Task<byte[]?> ReadAsync(FileResult file)
    {
        await using var stream = await file.OpenReadAsync();
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer);
        return buffer.ToArray();
    }
}
