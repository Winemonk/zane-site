using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using Zane.Api.Auditing;
using Zane.Api.Content;
using Zane.Domain.Content;
using Zane.Infrastructure.Persistence;

namespace Zane.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/posts")]
public sealed class AdminPostsController : ControllerBase
{
    private static readonly Dictionary<string, string> SupportedImportImageContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".png"] = "image/png",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif"
    };

    private const long MaxImportImageSize = 10 * 1024 * 1024;
    private readonly AppDbContext db;
    private readonly MarkdownRenderer renderer;
    private readonly LocalMediaStore mediaStore;

    public AdminPostsController(AppDbContext db, MarkdownRenderer renderer, LocalMediaStore mediaStore)
    {
        this.db = db;
        this.renderer = renderer;
        this.mediaStore = mediaStore;
    }

    [HttpGet]
    public async Task<object> List(
        [FromQuery] string? keyword,
        [FromQuery] string? status,
        [FromQuery] string? visibility,
        [FromQuery] Guid? categoryId,
        [FromQuery] Guid? columnId,
        CancellationToken cancellationToken)
    {
        var query = db.Posts
            .Include(post => post.Category)
            .Include(post => post.Column)
            .Include(post => post.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .Where(post => post.DeletedAt == null)
            .AsQueryable();

        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var normalizedKeyword = keyword.Trim();
            query = query.Where(post => post.Title.Contains(normalizedKeyword) || post.Summary.Contains(normalizedKeyword));
        }

        if (Enum.TryParse<PostStatus>(status, ignoreCase: true, out var parsedStatus))
        {
            query = query.Where(post => post.Status == parsedStatus);
        }

        if (Enum.TryParse<ContentVisibility>(visibility, ignoreCase: true, out var parsedVisibility))
        {
            query = query.Where(post => post.Visibility == parsedVisibility);
        }

        if (categoryId is not null)
        {
            query = query.Where(post => post.CategoryId == categoryId);
        }

        if (columnId is not null)
        {
            query = query.Where(post => post.ColumnId == columnId);
        }

        var posts = await query
            .OrderByDescending(post => post.UpdatedAt)
            .ToListAsync(cancellationToken);

        var items = posts.Select(ToAdminResponse).ToList();

        return new { items, nextCursor = (string?)null, hasMore = false };
    }

    [HttpPost]
    public async Task<ActionResult<AdminPostResponse>> Create(CreatePostRequest request, CancellationToken cancellationToken)
    {
        if (await db.Posts.AnyAsync(post => post.DeletedAt == null && post.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CategoryId is not null &&
            !await db.Categories.AnyAsync(category => category.Id == request.CategoryId && category.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "CATEGORY_NOT_FOUND", message = "Category does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.ColumnId is not null &&
            !await db.Columns.AnyAsync(column => column.Id == request.ColumnId && column.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COLUMN_NOT_FOUND", message = "Column does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CoverMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.CoverMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COVER_MEDIA_NOT_FOUND", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var tags = await db.Tags
            .Where(tag => request.TagIds.Contains(tag.Id) && tag.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (tags.Count != request.TagIds.Distinct().Count())
        {
            return BadRequest(new { code = "TAG_NOT_FOUND", message = "One or more tags do not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var now = DateTimeOffset.UtcNow;
        var post = new Post
        {
            Title = request.Title.Trim(),
            Slug = request.Slug.Trim(),
            Summary = request.Summary.Trim(),
            Markdown = request.Markdown,
            Html = renderer.Render(request.Markdown),
            CategoryId = request.CategoryId,
            ColumnId = request.ColumnId,
            CoverMediaId = request.CoverMediaId,
            Visibility = ParseVisibility(request.Visibility),
            ReadMinutes = ReadTime.FromMarkdown(request.Markdown),
            CreatedAt = now,
            UpdatedAt = now,
            ContentUpdatedAt = null,
            Tags = tags.Select(tag => new PostTag { TagId = tag.Id }).ToList()
        };

        db.Posts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        await LoadPostGraph(post, cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("import/markdown/batch")]
    public async Task<object> BatchImportMarkdown([FromForm] IReadOnlyList<IFormFile> files, CancellationToken cancellationToken)
    {
        var results = new List<PostImportResult>();
        var reservedSlugs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            var fileName = Path.GetFileName(file.FileName);
            if (IsZipFile(fileName))
            {
                await ImportZipFile(file, fileName, results, reservedSlugs, cancellationToken);
                continue;
            }

            if (!IsMarkdownFile(fileName))
            {
                results.Add(PostImportResult.Failed(fileName, "UNSUPPORTED_FILE_TYPE", "Only Markdown files are supported."));
                continue;
            }

            if (file.Length == 0)
            {
                results.Add(PostImportResult.Failed(fileName, "EMPTY_FILE", "Markdown file is empty."));
                continue;
            }

            var slug = SlugFromFileName(fileName);
            if (!reservedSlugs.Add(slug) ||
                await db.Posts.AnyAsync(post => post.DeletedAt == null && post.Slug == slug, cancellationToken))
            {
                results.Add(PostImportResult.Failed(fileName, "SLUG_EXISTS", "Slug already exists."));
                continue;
            }

            var markdown = await ReadFormFileText(file, cancellationToken);
            await ImportMarkdownDocument(fileName, fileName, slug, markdown, results, cancellationToken);
        }

        return new { items = results };
    }

    [HttpPost("batch/publish")]
    public async Task<object> BatchPublish(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.Status = PostStatus.Published;
            post.PublishedAt ??= now;
            post.ContentUpdatedAt = now;
            post.ScheduledPublishAt = null;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostPublished", "Post was published."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("batch/draft")]
    public async Task<object> BatchDraft(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.Status = PostStatus.Draft;
            post.ScheduledPublishAt = null;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostDrafted", "Post was set to draft."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("batch/delete")]
    public async Task<object> BatchDelete(BatchPostActionRequest request, CancellationToken cancellationToken)
    {
        var ids = request.Ids.Distinct().ToArray();
        var posts = await db.Posts
            .Where(post => ids.Contains(post.Id) && post.DeletedAt == null)
            .ToListAsync(cancellationToken);
        var now = DateTimeOffset.UtcNow;

        foreach (var post in posts)
        {
            post.DeletedAt = now;
            post.UpdatedAt = now;
            db.AuditLogs.Add(PostAuditLog(post, "PostDeleted", "Post was moved to recycle bin."));
        }

        await db.SaveChangesAsync(cancellationToken);
        return new { affected = posts.Count };
    }

    [HttpPost("{id:guid}/publish")]
    public async Task<ActionResult<AdminPostResponse>> Publish(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        var now = DateTimeOffset.UtcNow;
        post.Status = PostStatus.Published;
        post.PublishedAt ??= now;
        post.ContentUpdatedAt = now;
        post.ScheduledPublishAt = null;
        post.UpdatedAt = now;
        db.AuditLogs.Add(PostAuditLog(post, "PostPublished", "Post was published."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("{id:guid}/schedule")]
    public async Task<ActionResult<AdminPostResponse>> Schedule(Guid id, SchedulePostRequest request, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        if (request.PublishAt <= DateTimeOffset.UtcNow)
        {
            return BadRequest(new { code = "INVALID_SCHEDULE_TIME", message = "Schedule time must be in the future.", traceId = HttpContext.TraceIdentifier });
        }

        post.Status = PostStatus.Draft;
        post.ScheduledPublishAt = request.PublishAt.ToUniversalTime();
        post.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(PostAuditLog(
            post,
            "PostScheduled",
            $"Post was scheduled for {post.ScheduledPublishAt:O}."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPost("{id:guid}/draft")]
    public async Task<ActionResult<AdminPostResponse>> SetDraft(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        post.Status = PostStatus.Draft;
        post.ScheduledPublishAt = null;
        post.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditLogs.Add(PostAuditLog(post, "PostDrafted", "Post was set to draft."));
        await db.SaveChangesAsync(cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<AdminPostResponse>> Update(Guid id, CreatePostRequest request, CancellationToken cancellationToken)
    {
        var post = await db.Posts
            .Include(item => item.Category)
            .Include(item => item.Column)
            .Include(item => item.Tags)
            .ThenInclude(postTag => postTag.Tag)
            .FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);

        if (post is null)
        {
            return NotFound();
        }

        if (await db.Posts.AnyAsync(item => item.Id != id && item.DeletedAt == null && item.Slug == request.Slug, cancellationToken))
        {
            return Conflict(new { code = "SLUG_EXISTS", message = "Slug already exists.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CategoryId is not null &&
            !await db.Categories.AnyAsync(category => category.Id == request.CategoryId && category.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "CATEGORY_NOT_FOUND", message = "Category does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.ColumnId is not null &&
            !await db.Columns.AnyAsync(column => column.Id == request.ColumnId && column.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COLUMN_NOT_FOUND", message = "Column does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        if (request.CoverMediaId is not null &&
            !await db.MediaAssets.AnyAsync(media => media.Id == request.CoverMediaId && media.DeletedAt == null, cancellationToken))
        {
            return BadRequest(new { code = "COVER_MEDIA_NOT_FOUND", message = "Cover media does not exist.", traceId = HttpContext.TraceIdentifier });
        }

        var requestedTagIds = request.TagIds.Distinct().ToArray();
        var tags = await db.Tags
            .Where(tag => requestedTagIds.Contains(tag.Id) && tag.DeletedAt == null)
            .ToListAsync(cancellationToken);

        if (tags.Count != requestedTagIds.Length)
        {
            return BadRequest(new { code = "TAG_NOT_FOUND", message = "One or more tags do not exist.", traceId = HttpContext.TraceIdentifier });
        }

        post.Title = request.Title.Trim();
        post.Slug = request.Slug.Trim();
        post.Summary = request.Summary.Trim();
        post.Markdown = request.Markdown;
        post.Html = renderer.Render(request.Markdown);
        post.CategoryId = request.CategoryId;
        post.ColumnId = request.ColumnId;
        post.CoverMediaId = request.CoverMediaId;
        post.Visibility = ParseVisibility(request.Visibility);
        post.ReadMinutes = ReadTime.FromMarkdown(request.Markdown);
        post.UpdatedAt = DateTimeOffset.UtcNow;
        if (post.Status == PostStatus.Published)
        {
            post.ContentUpdatedAt = post.UpdatedAt;
        }

        db.PostTags.RemoveRange(post.Tags);
        post.Tags = tags.Select(tag => new PostTag { PostId = post.Id, TagId = tag.Id, Tag = tag }).ToList();
        await db.SaveChangesAsync(cancellationToken);
        await LoadPostGraph(post, cancellationToken);
        return ToAdminResponse(post);
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        var post = await db.Posts.FirstOrDefaultAsync(item => item.Id == id && item.DeletedAt == null, cancellationToken);
        if (post is null)
        {
            return NotFound();
        }

        post.DeletedAt = DateTimeOffset.UtcNow;
        post.UpdatedAt = post.DeletedAt.Value;
        db.AuditLogs.Add(PostAuditLog(post, "PostDeleted", "Post was moved to recycle bin."));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(new { deleted = true });
    }

    private Zane.Domain.Auditing.AuditLog PostAuditLog(Post post, string actionType, string summary)
    {
        return AdminAudit.FromClaims(User, actionType, "Post", post.Id, post.Title, summary);
    }

    private static ContentVisibility ParseVisibility(string? visibility)
    {
        return Enum.TryParse<ContentVisibility>(visibility, ignoreCase: true, out var parsed)
            ? parsed
            : ContentVisibility.Public;
    }

    private static bool IsMarkdownFile(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        return extension.Equals(".md", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".markdown", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsZipFile(string fileName)
    {
        return Path.GetExtension(fileName).Equals(".zip", StringComparison.OrdinalIgnoreCase);
    }

    private async Task ImportZipFile(
        IFormFile file,
        string fileName,
        List<PostImportResult> results,
        HashSet<string> reservedSlugs,
        CancellationToken cancellationToken)
    {
        var importedAnyMarkdown = false;

        await using var stream = file.OpenReadStream();
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: false);
        var entries = archive.Entries
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Name))
            .ToDictionary(entry => NormalizeZipPath(entry.FullName), StringComparer.OrdinalIgnoreCase);
        var mediaByPath = new Dictionary<string, MediaAsset>(StringComparer.OrdinalIgnoreCase);

        foreach (var (entryPath, entry) in entries.Where(item => IsMarkdownFile(item.Key)).OrderBy(item => item.Key))
        {
            importedAnyMarkdown = true;
            var entryFileName = ZipFileName(entryPath);
            var slug = SlugFromFileName(entryFileName);
            var resultFileName = $"{fileName}/{entryPath}";

            if (!reservedSlugs.Add(slug) ||
                await db.Posts.AnyAsync(post => post.DeletedAt == null && post.Slug == slug, cancellationToken))
            {
                results.Add(PostImportResult.Failed(resultFileName, "SLUG_EXISTS", "Slug already exists."));
                continue;
            }

            var markdown = await ReadZipEntryText(entry, cancellationToken);
            var failureCountBeforeRewrite = results.Count;
            markdown = await RewriteZipMarkdownImages(markdown, entryPath, entries, mediaByPath, results, resultFileName, cancellationToken);
            if (results.Count > failureCountBeforeRewrite)
            {
                continue;
            }

            await ImportMarkdownDocument(resultFileName, entryFileName, slug, markdown, results, cancellationToken);
        }

        if (!importedAnyMarkdown)
        {
            results.Add(PostImportResult.Failed(fileName, "NO_MARKDOWN_FILES", "Zip file does not contain Markdown files."));
        }
    }

    private async Task<string> RewriteZipMarkdownImages(
        string markdown,
        string markdownEntryPath,
        IReadOnlyDictionary<string, ZipArchiveEntry> entries,
        Dictionary<string, MediaAsset> mediaByPath,
        List<PostImportResult> results,
        string resultFileName,
        CancellationToken cancellationToken)
    {
        var basePath = ZipDirectory(markdownEntryPath);
        var matches = Regex.Matches(markdown, @"!\[([^\]]*)\]\(([^)\s]+)(?:\s+""[^""]*"")?\)");
        var replacements = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (Match match in matches)
        {
            var originalPath = match.Groups[2].Value;
            if (!IsRelativeMarkdownImagePath(originalPath))
            {
                continue;
            }

            var zipPath = NormalizeZipPath($"{basePath}/{originalPath}");
            if (!entries.TryGetValue(zipPath, out var entry))
            {
                results.Add(PostImportResult.Failed(resultFileName, "IMAGE_NOT_FOUND", $"Image not found in zip: {originalPath}"));
                continue;
            }

            if (!SupportedImportImageContentTypes.ContainsKey(Path.GetExtension(entry.Name)))
            {
                results.Add(PostImportResult.Failed(resultFileName, "UNSUPPORTED_MEDIA_TYPE", $"Unsupported image type: {originalPath}"));
                continue;
            }

            if (entry.Length > MaxImportImageSize)
            {
                results.Add(PostImportResult.Failed(resultFileName, "FILE_TOO_LARGE", $"Image must be 10MB or smaller: {originalPath}"));
                continue;
            }

            if (!mediaByPath.TryGetValue(zipPath, out var media))
            {
                var bytes = await ReadZipEntryBytes(entry, cancellationToken);
                media = CreateImportMediaAsset(entry.Name, bytes.LongLength);
                await SaveImportMediaAsync(media, bytes, cancellationToken);
                db.MediaAssets.Add(media);
                mediaByPath[zipPath] = media;
            }

            replacements[originalPath] = $"/media/{media.ObjectKey}";
        }

        foreach (var (from, to) in replacements)
        {
            markdown = markdown.Replace($"({from})", $"({to})", StringComparison.Ordinal);
        }

        return markdown;
    }

    private async Task ImportMarkdownDocument(
        string resultFileName,
        string sourceFileName,
        string slug,
        string markdown,
        List<PostImportResult> results,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var title = ExtractTitle(markdown, sourceFileName);
        var post = new Post
        {
            Title = title,
            Slug = slug,
            Summary = ExtractSummary(markdown, title),
            Markdown = markdown,
            Html = renderer.Render(markdown),
            Visibility = ContentVisibility.Public,
            Status = PostStatus.Draft,
            ReadMinutes = ReadTime.FromMarkdown(markdown),
            CreatedAt = now,
            UpdatedAt = now,
            ContentUpdatedAt = null
        };

        db.Posts.Add(post);
        await db.SaveChangesAsync(cancellationToken);
        await LoadPostGraph(post, cancellationToken);
        results.Add(PostImportResult.Imported(resultFileName, ToAdminResponse(post)));
    }

    private async Task SaveImportMediaAsync(MediaAsset media, byte[] bytes, CancellationToken cancellationToken)
    {
        await using var stream = new MemoryStream(bytes);
        var file = new FormFile(stream, 0, bytes.Length, "file", media.FileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = media.ContentType
        };

        await mediaStore.SaveOriginalAndThumbnailAsync(file, media.ObjectKey, media.ThumbnailObjectKey!, cancellationToken);
    }

    private static MediaAsset CreateImportMediaAsset(string fileName, long sizeBytes)
    {
        var extension = Path.GetExtension(fileName);
        var now = DateTimeOffset.UtcNow;
        var token = Guid.NewGuid().ToString("N");

        return new MediaAsset
        {
            FileName = Path.GetFileName(fileName),
            ObjectKey = $"media/{now:yyyy/MM}/{token}{extension.ToLowerInvariant()}",
            ThumbnailObjectKey = $"media/thumbs/{now:yyyy/MM}/{token}.webp",
            ContentType = SupportedImportImageContentTypes[extension],
            SizeBytes = sizeBytes,
            CreatedAt = now,
            UpdatedAt = now
        };
    }

    private static async Task<string> ReadFormFileText(IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static async Task<string> ReadZipEntryText(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = entry.Open();
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    private static async Task<byte[]> ReadZipEntryBytes(ZipArchiveEntry entry, CancellationToken cancellationToken)
    {
        await using var stream = entry.Open();
        await using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    private static string NormalizeZipPath(string path)
    {
        var parts = path
            .Replace('\\', '/')
            .Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => part != ".")
            .ToList();
        var normalized = new List<string>();

        foreach (var part in parts)
        {
            if (part == "..")
            {
                if (normalized.Count > 0)
                {
                    normalized.RemoveAt(normalized.Count - 1);
                }

                continue;
            }

            normalized.Add(part);
        }

        return string.Join('/', normalized);
    }

    private static string ZipDirectory(string path)
    {
        var normalized = NormalizeZipPath(path);
        var index = normalized.LastIndexOf('/');
        return index < 0 ? string.Empty : normalized[..index];
    }

    private static string ZipFileName(string path)
    {
        var normalized = NormalizeZipPath(path);
        var index = normalized.LastIndexOf('/');
        return index < 0 ? normalized : normalized[(index + 1)..];
    }

    private static bool IsRelativeMarkdownImagePath(string path)
    {
        return !path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) &&
            !path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) &&
            !path.StartsWith("data:", StringComparison.OrdinalIgnoreCase) &&
            !path.StartsWith("#", StringComparison.Ordinal) &&
            !path.StartsWith("/", StringComparison.Ordinal);
    }

    private static string SlugFromFileName(string fileName)
    {
        var name = Path.GetFileNameWithoutExtension(fileName).Trim().ToLowerInvariant();
        var slug = Regex.Replace(name, @"[^a-z0-9]+", "-").Trim('-');
        return string.IsNullOrWhiteSpace(slug) ? $"post-{Guid.NewGuid():N}" : slug;
    }

    private static string ExtractTitle(string markdown, string fileName)
    {
        using var reader = new StringReader(markdown);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                var title = trimmed[2..].Trim();
                if (!string.IsNullOrWhiteSpace(title))
                {
                    return title.Length <= 100 ? title : title[..100];
                }
            }
        }

        var fallback = Path.GetFileNameWithoutExtension(fileName)
            .Replace('-', ' ')
            .Replace('_', ' ')
            .Trim();
        fallback = Regex.Replace(fallback, @"\s+", " ");
        return string.Join(' ', fallback
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]));
    }

    private static string ExtractSummary(string markdown, string title)
    {
        var text = Regex.Replace(markdown, @"```[\s\S]*?```", " ");
        text = Regex.Replace(text, @"!\[[^\]]*\]\([^)]+\)", " ");
        text = Regex.Replace(text, @"\[[^\]]+\]\([^)]+\)", match => match.Value.Split(']')[0].TrimStart('['));
        text = Regex.Replace(text, @"^\s{0,3}#{1,6}\s+", string.Empty, RegexOptions.Multiline);
        text = Regex.Replace(text, @"[`>*_\-\[\]#]", " ");
        text = Regex.Replace(text, @"\s+", " ").Trim();

        if (text.StartsWith(title, StringComparison.OrdinalIgnoreCase))
        {
            text = text[title.Length..].Trim();
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            text = title;
        }

        return text.Length <= 200 ? text : text[..200];
    }

    private async Task LoadPostGraph(Post post, CancellationToken cancellationToken)
    {
        await db.Entry(post).Reference(item => item.Category).LoadAsync(cancellationToken);
        await db.Entry(post).Reference(item => item.Column).LoadAsync(cancellationToken);
        await db.Entry(post).Collection(item => item.Tags).LoadAsync(cancellationToken);

        foreach (var postTag in post.Tags)
        {
            await db.Entry(postTag).Reference(item => item.Tag).LoadAsync(cancellationToken);
        }
    }

    private static AdminPostResponse ToAdminResponse(Post post)
    {
        return new AdminPostResponse(
            post.Id,
            post.Title,
            post.Slug,
            post.Summary,
            post.Markdown,
            post.Html,
            post.Status.ToString(),
            post.Visibility.ToString(),
            post.Category is null ? null : new CategoryDto(post.Category.Id, post.Category.Name, post.Category.Slug),
            post.Column is null ? null : new ColumnDto(post.Column.Id, post.Column.Title, post.Column.Slug, post.Column.Visibility.ToString()),
            post.CoverMediaId,
            post.Tags.Select(postTag => new TagDto(postTag.Tag!.Id, postTag.Tag.Name, postTag.Tag.Slug, postTag.Tag.Kind.ToString())).ToList(),
            post.ReadMinutes,
            post.PublishedAt,
            post.ScheduledPublishAt,
            post.UpdatedAt);
    }

    public sealed record CreatePostRequest(
        string Title,
        string Slug,
        string Summary,
        string Markdown,
        string? Visibility,
        Guid? CategoryId,
        Guid? ColumnId,
        Guid? CoverMediaId,
        IReadOnlyCollection<Guid> TagIds);

    public sealed record BatchPostActionRequest(IReadOnlyCollection<Guid> Ids);

    public sealed record SchedulePostRequest(DateTimeOffset PublishAt);

    public sealed record AdminPostResponse(
        Guid Id,
        string Title,
        string Slug,
        string Summary,
        string Markdown,
        string Html,
        string Status,
        string Visibility,
        CategoryDto? Category,
        ColumnDto? Column,
        Guid? CoverMediaId,
        IReadOnlyCollection<TagDto> Tags,
        int ReadMinutes,
        DateTimeOffset? PublishedAt,
        DateTimeOffset? ScheduledPublishAt,
        DateTimeOffset UpdatedAt);

    public sealed record CategoryDto(Guid Id, string Name, string Slug);
    public sealed record ColumnDto(Guid Id, string Title, string Slug, string Visibility);
    public sealed record TagDto(Guid Id, string Name, string Slug, string Kind);

    public sealed record PostImportResult(
        string FileName,
        bool Success,
        AdminPostResponse? Post,
        string? Code,
        string? Message)
    {
        public static PostImportResult Imported(string fileName, AdminPostResponse post)
        {
            return new PostImportResult(fileName, true, post, null, null);
        }

        public static PostImportResult Failed(string fileName, string code, string message)
        {
            return new PostImportResult(fileName, false, null, code, message);
        }
    }
}
