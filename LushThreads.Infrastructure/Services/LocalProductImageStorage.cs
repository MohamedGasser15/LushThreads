using LushThreads.Application.ServiceInterfaces;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using SkiaSharp;

namespace LushThreads.Infrastructure.Services
{
    /// <summary>
    /// Validates, decodes, stores, and safely deletes product images under wwwroot/img/products.
    /// </summary>
    public class LocalProductImageStorage : IProductImageStorage
    {
        private const int MaxImageSizeBytes = 5 * 1024 * 1024;
        private const int MaxImageDimensionPx = 4096;
        private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".jpg", ".jpeg", ".png", ".webp"
        };

        private readonly IWebHostEnvironment _webHostEnvironment;
        private readonly ILogger<LocalProductImageStorage> _logger;

        public LocalProductImageStorage(
            IWebHostEnvironment webHostEnvironment,
            ILogger<LocalProductImageStorage> logger)
        {
            _webHostEnvironment = webHostEnvironment;
            _logger = logger;
        }

        public async Task<string> SaveProductImageAsync(
            ImageUploadInput? file,
            string? croppedImageBase64,
            CancellationToken cancellationToken = default)
        {
            var wwwRootPath = _webHostEnvironment.WebRootPath;
            var productPath = Path.GetFullPath(Path.Combine(wwwRootPath, "img", "products"));
            if (!Directory.Exists(productPath))
                Directory.CreateDirectory(productPath);

            byte[] imageBytes;
            string extension;

            if (!string.IsNullOrEmpty(croppedImageBase64))
            {
                var parts = croppedImageBase64.Split(',');
                if (parts.Length != 2)
                    throw new InvalidOperationException("Invalid cropped image format.");

                var header = parts[0];
                var base64Data = parts[1];
                if (base64Data.Length > 7_500_000)
                    throw new InvalidOperationException("Cropped image exceeds maximum allowed size of 5 MB.");

                try
                {
                    imageBytes = Convert.FromBase64String(base64Data);
                }
                catch (FormatException)
                {
                    throw new InvalidOperationException("Invalid base64 image payload.");
                }

                if (imageBytes.Length == 0 || imageBytes.Length > MaxImageSizeBytes)
                    throw new InvalidOperationException("Image file size must be between 1 byte and 5 MB.");

                if (header.StartsWith("data:image/jpeg", StringComparison.OrdinalIgnoreCase) ||
                    header.StartsWith("data:image/jpg", StringComparison.OrdinalIgnoreCase))
                {
                    extension = ".jpg";
                }
                else if (header.StartsWith("data:image/png", StringComparison.OrdinalIgnoreCase))
                {
                    extension = ".png";
                }
                else if (header.StartsWith("data:image/webp", StringComparison.OrdinalIgnoreCase))
                {
                    extension = ".webp";
                }
                else
                {
                    throw new InvalidOperationException("Unsupported image format. Only JPG, PNG, and WebP are allowed.");
                }
            }
            else if (file != null)
            {
                if (file.Length <= 0 || file.Length > MaxImageSizeBytes)
                    throw new InvalidOperationException("Image file size must be between 1 byte and 5 MB.");

                extension = Path.GetExtension(file.FileName);
                if (string.IsNullOrEmpty(extension) || !AllowedImageExtensions.Contains(extension))
                    throw new InvalidOperationException("Invalid image file type. Only JPG, PNG, and WebP are allowed.");

                using var ms = new MemoryStream((int)file.Length);
                await file.Content.CopyToAsync(ms, cancellationToken);
                imageBytes = ms.ToArray();
            }
            else
            {
                throw new InvalidOperationException("Unexpected error: no image source available.");
            }

            if (!ValidateImageContentAndDimensions(imageBytes, extension, out var width, out var height))
                throw new InvalidOperationException("Invalid or corrupted image file, or image dimensions exceed 4096x4096.");

            _logger.LogDebug("Validated image ({Extension}, {Width}x{Height}, {Size} bytes).", extension, width, height, imageBytes.Length);

            var fileName = Guid.NewGuid().ToString("N") + extension.ToLowerInvariant();
            var targetPath = Path.GetFullPath(Path.Combine(productPath, fileName));
            if (!targetPath.StartsWith(productPath + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid target image path.");

            await File.WriteAllBytesAsync(targetPath, imageBytes, cancellationToken);
            return @"\img\products\" + fileName;
        }

        public void TryDeleteProductImage(string? imageUrl)
        {
            if (string.IsNullOrWhiteSpace(imageUrl))
                return;

            try
            {
                var wwwRootPath = _webHostEnvironment.WebRootPath;
                var productPath = Path.GetFullPath(Path.Combine(wwwRootPath, "img", "products"));
                var relative = imageUrl.TrimStart('/', '\\');
                if (string.IsNullOrWhiteSpace(relative))
                    return;

                var candidatePath = Path.GetFullPath(Path.Combine(wwwRootPath, relative));
                var allowedRoot = productPath + Path.DirectorySeparatorChar;
                if (!candidatePath.StartsWith(allowedRoot, StringComparison.OrdinalIgnoreCase))
                {
                    _logger.LogWarning("Blocked attempt to delete file outside product image directory: {CandidatePath}", candidatePath);
                    return;
                }

                if (File.Exists(candidatePath))
                {
                    File.Delete(candidatePath);
                    _logger.LogDebug("Deleted product image: {ImagePath}", candidatePath);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to clean up product image '{ImageUrl}'.", imageUrl);
            }
        }

        private static bool ValidateImageContentAndDimensions(byte[] data, string extension, out int width, out int height)
        {
            width = 0;
            height = 0;

            if (data == null || data.Length == 0)
                return false;

            try
            {
                using var ms = new MemoryStream(data, writable: false);
                using var codec = SKCodec.Create(ms);
                if (codec == null)
                    return false;

                var matchesExtension = extension.ToLowerInvariant() switch
                {
                    ".png" => codec.EncodedFormat == SKEncodedImageFormat.Png,
                    ".jpg" or ".jpeg" => codec.EncodedFormat == SKEncodedImageFormat.Jpeg,
                    ".webp" => codec.EncodedFormat == SKEncodedImageFormat.Webp,
                    _ => false
                };

                if (!matchesExtension)
                    return false;

                var info = codec.Info;
                if (info.Width < 1 || info.Width > MaxImageDimensionPx ||
                    info.Height < 1 || info.Height > MaxImageDimensionPx)
                    return false;

                using var bitmap = SKBitmap.Decode(codec);
                if (bitmap == null)
                    return false;

                width = bitmap.Width;
                height = bitmap.Height;

                return width is >= 1 and <= MaxImageDimensionPx &&
                       height is >= 1 and <= MaxImageDimensionPx;
            }
            catch
            {
                return false;
            }
        }
    }
}
