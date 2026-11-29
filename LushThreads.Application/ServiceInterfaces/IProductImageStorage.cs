namespace LushThreads.Application.ServiceInterfaces
{
    /// <summary>
    /// Framework-independent uploaded image payload.
    /// </summary>
    public sealed record ImageUploadInput(Stream Content, string FileName, long Length);

    /// <summary>
    /// Abstraction for validating, decoding, storing, and safely deleting product images.
    /// </summary>
    public interface IProductImageStorage
    {
        Task<string> SaveProductImageAsync(
            ImageUploadInput? file,
            string? croppedImageBase64,
            CancellationToken cancellationToken = default);

        void TryDeleteProductImage(string? imageUrl);
    }
}
