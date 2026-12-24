using Hrms.Shared.Primitives;

namespace Hrms.Web.Infrastructure;

/// <summary>
/// Supporting documents for leave requests (often medical). They are kept outside wwwroot, so the
/// only way to read one is through the authorised download action.
/// </summary>
public class LeaveDocumentStore
{
    public const long MaxBytes = 2 * 1024 * 1024;

    private static readonly Dictionary<string, (byte[] Signature, string ContentType)> Types = new()
    {
        [".pdf"] = ("%PDF-"u8.ToArray(), "application/pdf"),
        [".jpg"] = (new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg"),
        [".jpeg"] = (new byte[] { 0xFF, 0xD8, 0xFF }, "image/jpeg"),
        [".png"] = (new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, "image/png")
    };

    private readonly string _root;

    public LeaveDocumentStore(IWebHostEnvironment environment)
    {
        _root = Path.Combine(environment.ContentRootPath, "App_Data", "leave-documents");
    }

    public async Task<Result<string>> SaveAsync(IFormFile file, CancellationToken cancellationToken = default)
    {
        if (file.Length == 0 || file.Length > MaxBytes)
        {
            return Result<string>.Failure("The document must be between 1 byte and 2 MB.");
        }

        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!Types.TryGetValue(extension, out var type))
        {
            return Result<string>.Failure("Only PDF, JPG and PNG documents are allowed.");
        }

        using var buffer = new MemoryStream();
        await file.CopyToAsync(buffer, cancellationToken);
        var bytes = buffer.ToArray();
        if (!bytes.AsSpan().StartsWith(type.Signature))
        {
            return Result<string>.Failure("The file content does not match its extension.");
        }

        Directory.CreateDirectory(_root);
        var key = Guid.NewGuid().ToString("N") + extension;
        await File.WriteAllBytesAsync(Path.Combine(_root, key), bytes, cancellationToken);
        return Result<string>.Success(key);
    }

    public void Delete(string key)
    {
        var path = PathFor(key);
        if (path != null)
        {
            File.Delete(path);
        }
    }

    public (string Path, string ContentType)? Find(string key)
    {
        var path = PathFor(key);
        return path != null && Types.TryGetValue(Path.GetExtension(path), out var type)
            ? (path, type.ContentType)
            : null;
    }

    private string? PathFor(string key)
    {
        // Keys are file names we generated; anything with a directory part is refused.
        if (string.IsNullOrWhiteSpace(key) || key != Path.GetFileName(key))
        {
            return null;
        }

        var path = Path.Combine(_root, key);
        return File.Exists(path) ? path : null;
    }
}
