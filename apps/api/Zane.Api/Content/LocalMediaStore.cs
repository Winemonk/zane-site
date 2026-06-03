using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace Zane.Api.Content;

public sealed class LocalMediaStore
{
    private const int ThumbnailMaxSize = 320;
    private readonly string rootPath;

    public LocalMediaStore(IWebHostEnvironment environment, IConfiguration configuration)
    {
        rootPath = configuration["Media:StoragePath"] ??
            Path.Combine(environment.ContentRootPath, "App_Data", "media");
    }

    public async Task SaveOriginalAndThumbnailAsync(
        IFormFile file,
        string objectKey,
        string thumbnailObjectKey,
        CancellationToken cancellationToken)
    {
        await using var input = file.OpenReadStream();
        await using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();

        await WriteBytesAsync(objectKey, bytes, cancellationToken);
        var thumbnailBytes = await CreateThumbnailAsync(bytes, cancellationToken);
        await WriteBytesAsync(thumbnailObjectKey, thumbnailBytes, cancellationToken);
    }

    public FileStream? OpenRead(string objectKey)
    {
        if (objectKey.Contains("..", StringComparison.Ordinal) ||
            Path.IsPathRooted(objectKey))
        {
            return null;
        }

        var fullPath = GetSafePath(objectKey);
        return File.Exists(fullPath) ? File.OpenRead(fullPath) : null;
    }

    public void DeleteIfExists(string? objectKey)
    {
        if (string.IsNullOrWhiteSpace(objectKey) ||
            objectKey.Contains("..", StringComparison.Ordinal) ||
            Path.IsPathRooted(objectKey))
        {
            return;
        }

        var fullPath = GetSafePath(objectKey);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private async Task<byte[]> CreateThumbnailAsync(byte[] sourceBytes, CancellationToken cancellationToken)
    {
        try
        {
            await using var input = new MemoryStream(sourceBytes);
            using var image = await Image.LoadAsync(input, cancellationToken);
            image.Mutate(context => context.Resize(new ResizeOptions
            {
                Mode = ResizeMode.Max,
                Size = new Size(ThumbnailMaxSize, ThumbnailMaxSize)
            }));

            await using var output = new MemoryStream();
            await image.SaveAsWebpAsync(output, new WebpEncoder { Quality = 75 }, cancellationToken);
            return output.ToArray();
        }
        catch (UnknownImageFormatException)
        {
            return sourceBytes;
        }
        catch (InvalidImageContentException)
        {
            return sourceBytes;
        }
    }

    private async Task WriteBytesAsync(string objectKey, byte[] bytes, CancellationToken cancellationToken)
    {
        var fullPath = GetSafePath(objectKey);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        await File.WriteAllBytesAsync(fullPath, bytes, cancellationToken);
    }

    private string GetSafePath(string objectKey)
    {
        var relativePath = objectKey.Replace('/', Path.DirectorySeparatorChar);
        var fullPath = Path.GetFullPath(Path.Combine(rootPath, relativePath));
        var fullRootPath = Path.GetFullPath(rootPath);

        if (!fullPath.StartsWith(fullRootPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Media object key resolves outside the storage root.");
        }

        return fullPath;
    }
}
