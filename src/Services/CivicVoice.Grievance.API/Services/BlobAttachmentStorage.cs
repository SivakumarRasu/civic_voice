using System.Security.Cryptography;
using System.Text;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using CivicVoice.Grievance.API.Models;
using CivicVoice.Shared.Contracts;
using Microsoft.AspNetCore.Http;

namespace CivicVoice.Grievance.API.Services;

public interface IBlobAttachmentStorage
{
    Task<PhotographMetadataRequest> UploadAsync(IFormFile file, string ownerId, CancellationToken ct);
    Task<bool> IsOwnedAsync(PhotographMetadataRequest photo, string ownerId, CancellationToken ct);
    Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct);
}

public sealed class BlobAttachmentStorage(IConfiguration configuration) : IBlobAttachmentStorage
{
    private const int MaximumSizeBytes = 5 * 1024 * 1024;
    private readonly BlobServiceClient? _client = CreateClient(configuration);
    private readonly string _containerName = configuration["BlobStorage:ContainerName"] ?? "civicvoice-attachments";

    public async Task<PhotographMetadataRequest> UploadAsync(
        IFormFile file, string ownerId, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (string.IsNullOrWhiteSpace(ownerId))
        {
            throw new CivicVoiceApiException(401, "Authentication required", "A valid citizen identity is required.");
        }

        var (contentType, extension) = ResolveImageType(file.ContentType);
        var originalFileName = Path.GetFileName(file.FileName);
        if (file.Length is < 1 or > MaximumSizeBytes || string.IsNullOrWhiteSpace(originalFileName))
        {
            throw InvalidPhoto();
        }

        await using var buffer = new MemoryStream();
        await using (var source = file.OpenReadStream())
        {
            var chunk = new byte[81920];
            int read;
            while ((read = await source.ReadAsync(chunk, ct)) > 0)
            {
                if (buffer.Length + read > MaximumSizeBytes)
                {
                    throw InvalidPhoto();
                }

                await buffer.WriteAsync(chunk.AsMemory(0, read), ct);
            }
        }

        if (buffer.Length == 0 || !HasValidSignature(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), contentType))
        {
            throw InvalidPhoto();
        }

        var storedFileName = $"{Guid.NewGuid():N}{extension}";
        var storageKey = $"complaints/{Guid.NewGuid():N}/{storedFileName}";
        var container = GetContainer();
        await container.CreateIfNotExistsAsync(PublicAccessType.None, cancellationToken: ct);
        var blob = container.GetBlobClient(storageKey);
        buffer.Position = 0;
        await blob.UploadAsync(buffer, new BlobUploadOptions
        {
            HttpHeaders = new BlobHttpHeaders { ContentType = contentType },
            Metadata = new Dictionary<string, string>
            {
                ["owner"] = OwnerHash(ownerId)
            }
        }, ct);

        return new PhotographMetadataRequest
        {
            FileName = originalFileName[..Math.Min(originalFileName.Length, 255)],
            ContentType = contentType,
            SizeBytes = buffer.Length,
            StorageKey = storageKey
        };
    }

    public async Task<bool> IsOwnedAsync(
        PhotographMetadataRequest photo, string ownerId, CancellationToken ct)
    {
        if (photo.StorageKey.Contains("..", StringComparison.Ordinal) ||
            !photo.StorageKey.StartsWith("complaints/", StringComparison.Ordinal))
        {
            return false;
        }

        var container = GetContainer();
        if (!(await container.ExistsAsync(ct)).Value)
        {
            return false;
        }

        var blob = container.GetBlobClient(photo.StorageKey);
        if (!(await blob.ExistsAsync(ct)).Value)
        {
            return false;
        }

        var properties = await blob.GetPropertiesAsync(cancellationToken: ct);
        return properties.Value.Metadata.TryGetValue("owner", out var ownerHash) &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(ownerHash), Encoding.ASCII.GetBytes(OwnerHash(ownerId))) &&
            properties.Value.ContentLength == photo.SizeBytes &&
            string.Equals(properties.Value.ContentType, photo.ContentType, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(storageKey) ||
            storageKey.Contains("..", StringComparison.Ordinal) ||
            !storageKey.StartsWith("complaints/", StringComparison.Ordinal))
        {
            return null;
        }

        var container = GetContainer();
        if (!(await container.ExistsAsync(ct)).Value)
        {
            return null;
        }

        var blob = container.GetBlobClient(storageKey);
        if (!(await blob.ExistsAsync(ct)).Value)
        {
            return null;
        }

        return await blob.OpenReadAsync(cancellationToken: ct);
    }

    private BlobContainerClient GetContainer()
    {
        var client = _client ?? throw new CivicVoiceApiException(
            503, "Photo storage unavailable",
            "Blob storage is not configured. Configure BlobStorage:ConnectionString before uploading photographs.");
        return client.GetBlobContainerClient(_containerName);
    }

    private static BlobServiceClient? CreateClient(IConfiguration configuration)
    {
        var connectionString = configuration["BlobStorage:ConnectionString"];
        return string.IsNullOrWhiteSpace(connectionString)
            ? null
            : new BlobServiceClient(connectionString);
    }

    private static (string ContentType, string Extension) ResolveImageType(string? contentType) =>
        contentType?.ToLowerInvariant() switch
        {
            "image/jpeg" => ("image/jpeg", ".jpg"),
            "image/png" => ("image/png", ".png"),
            "image/webp" => ("image/webp", ".webp"),
            _ => throw InvalidPhoto()
        };

    private static bool HasValidSignature(ReadOnlySpan<byte> bytes, string contentType) =>
        contentType switch
        {
            "image/jpeg" => bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF,
            "image/png" => bytes.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }),
            "image/webp" => bytes.Length >= 12 &&
                Encoding.ASCII.GetString(bytes[..4]) == "RIFF" &&
                Encoding.ASCII.GetString(bytes[8..12]) == "WEBP",
            _ => false
        };

    private static string OwnerHash(string ownerId) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ownerId)));

    private static CivicVoiceApiException InvalidPhoto() =>
        new(422, "Invalid photograph", "Upload a valid JPEG, PNG or WebP image up to 5 MB.");
}
