using Microsoft.EntityFrameworkCore;
using Zane.Domain.Auditing;
using Zane.Domain.Content;
using Zane.Domain.Notifications;
using Zane.Domain.Users;

namespace Zane.Infrastructure.Persistence;

public sealed class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<EmailVerificationCode> EmailVerificationCodes => Set<EmailVerificationCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();
    public DbSet<NotificationEvent> NotificationEvents => Set<NotificationEvent>();
    public DbSet<EmailDeliveryTask> EmailDeliveryTasks => Set<EmailDeliveryTask>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Column> Columns => Set<Column>();
    public DbSet<Moment> Moments => Set<Moment>();
    public DbSet<SitePage> SitePages => Set<SitePage>();
    public DbSet<SiteSettings> SiteSettings => Set<SiteSettings>();
    public DbSet<HomeRecommendation> HomeRecommendations => Set<HomeRecommendation>();
    public DbSet<Post> Posts => Set<Post>();
    public DbSet<PostTag> PostTags => Set<PostTag>();
    public DbSet<PostLike> PostLikes => Set<PostLike>();
    public DbSet<PostFavorite> PostFavorites => Set<PostFavorite>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();
    public DbSet<EmailTemplate> EmailTemplates => Set<EmailTemplate>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users");
            entity.HasKey(user => user.Id);

            entity.Property(user => user.Id).HasColumnName("id");
            entity.Property(user => user.Nickname).HasColumnName("nickname").HasMaxLength(20).IsRequired();
            entity.Property(user => user.Email).HasColumnName("email").HasMaxLength(320);
            entity.Property(user => user.PasswordHash).HasColumnName("password_hash");
            entity.Property(user => user.Role).HasColumnName("role").HasConversion<string>().HasMaxLength(32);
            entity.Property(user => user.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(user => user.AvatarMediaId).HasColumnName("avatar_media_id");
            entity.Property(user => user.DeletedEmailHash).HasColumnName("deleted_email_hash").HasMaxLength(128);
            entity.Property(user => user.CreatedAt).HasColumnName("created_at");
            entity.Property(user => user.UpdatedAt).HasColumnName("updated_at");
            entity.Property(user => user.DeletedAt).HasColumnName("deleted_at");
            entity.Property(user => user.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(user => user.AvatarMedia).WithMany().HasForeignKey(user => user.AvatarMediaId).OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(user => user.Nickname).IsUnique();
            entity.HasIndex(user => user.Email)
                .IsUnique()
                .HasFilter("status IN ('Active', 'Banned')");
        });

        modelBuilder.Entity<EmailVerificationCode>(entity =>
        {
            entity.ToTable("email_verification_codes");
            entity.HasKey(code => code.Id);
            entity.Property(code => code.Id).HasColumnName("id");
            entity.Property(code => code.Email).HasColumnName("email").HasMaxLength(320).IsRequired();
            entity.Property(code => code.Purpose).HasColumnName("purpose").HasMaxLength(40).IsRequired();
            entity.Property(code => code.CodeHash).HasColumnName("code_hash").HasMaxLength(128).IsRequired();
            entity.Property(code => code.PlainCodeForDevelopment).HasColumnName("plain_code_for_development").HasMaxLength(16);
            entity.Property(code => code.CreatedAt).HasColumnName("created_at");
            entity.Property(code => code.ExpiresAt).HasColumnName("expires_at");
            entity.Property(code => code.UsedAt).HasColumnName("used_at");
            entity.Property(code => code.InvalidatedAt).HasColumnName("invalidated_at");
            entity.HasIndex(code => new { code.Email, code.Purpose, code.CreatedAt });
            entity.HasIndex(code => new { code.Email, code.Purpose, code.UsedAt, code.InvalidatedAt });
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");
            entity.HasKey(token => token.Id);
            entity.Property(token => token.Id).HasColumnName("id");
            entity.Property(token => token.UserId).HasColumnName("user_id");
            entity.Property(token => token.TokenHash).HasColumnName("token_hash").HasMaxLength(128).IsRequired();
            entity.Property(token => token.CreatedAt).HasColumnName("created_at");
            entity.Property(token => token.ExpiresAt).HasColumnName("expires_at");
            entity.Property(token => token.RevokedAt).HasColumnName("revoked_at");
            entity.HasOne(token => token.User).WithMany().HasForeignKey(token => token.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(token => token.TokenHash).IsUnique();
            entity.HasIndex(token => new { token.UserId, token.ExpiresAt });
        });

        modelBuilder.Entity<NotificationPreference>(entity =>
        {
            entity.ToTable("notification_preferences");
            entity.HasKey(preference => preference.UserId);
            entity.Property(preference => preference.UserId).HasColumnName("user_id");
            entity.Property(preference => preference.CommentApprovedEmail).HasColumnName("comment_approved_email");
            entity.Property(preference => preference.CommentRepliedEmail).HasColumnName("comment_replied_email");
            entity.Property(preference => preference.ScheduledPostPublishedEmail).HasColumnName("scheduled_post_published_email");
            entity.Property(preference => preference.UpdatedAt).HasColumnName("updated_at");
            entity.HasOne(preference => preference.User).WithMany().HasForeignKey(preference => preference.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<NotificationEvent>(entity =>
        {
            entity.ToTable("notification_events");
            entity.HasKey(notification => notification.Id);
            entity.Property(notification => notification.Id).HasColumnName("id");
            entity.Property(notification => notification.RecipientUserId).HasColumnName("recipient_user_id");
            entity.Property(notification => notification.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(notification => notification.Type).HasColumnName("type").HasConversion<string>().HasMaxLength(64);
            entity.Property(notification => notification.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(notification => notification.Message).HasColumnName("message").HasMaxLength(1000).IsRequired();
            entity.Property(notification => notification.TargetType).HasColumnName("target_type").HasMaxLength(64).IsRequired();
            entity.Property(notification => notification.TargetId).HasColumnName("target_id");
            entity.Property(notification => notification.TargetUrl).HasColumnName("target_url").HasMaxLength(500).IsRequired();
            entity.Property(notification => notification.CreatedAt).HasColumnName("created_at");
            entity.Property(notification => notification.ReadAt).HasColumnName("read_at");
            entity.Property(notification => notification.DeletedAt).HasColumnName("deleted_at");
            entity.HasOne(notification => notification.RecipientUser).WithMany().HasForeignKey(notification => notification.RecipientUserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(notification => notification.ActorUser).WithMany().HasForeignKey(notification => notification.ActorUserId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(notification => new { notification.RecipientUserId, notification.DeletedAt, notification.CreatedAt });
            entity.HasIndex(notification => new { notification.RecipientUserId, notification.ReadAt });
        });

        modelBuilder.Entity<EmailTemplate>(entity =>
        {
            entity.ToTable("email_templates");
            entity.HasKey(template => template.Id);
            entity.Property(template => template.Id).HasColumnName("id");
            entity.Property(template => template.Key).HasColumnName("key").HasMaxLength(80).IsRequired();
            entity.Property(template => template.Name).HasColumnName("name").HasMaxLength(120).IsRequired();
            entity.Property(template => template.Subject).HasColumnName("subject").HasMaxLength(200).IsRequired();
            entity.Property(template => template.HtmlBody).HasColumnName("html_body").IsRequired();
            entity.Property(template => template.TextBody).HasColumnName("text_body").IsRequired();
            entity.Property(template => template.CreatedAt).HasColumnName("created_at");
            entity.Property(template => template.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(template => template.Key).IsUnique();
        });

        modelBuilder.Entity<EmailDeliveryTask>(entity =>
        {
            entity.ToTable("email_delivery_tasks");
            entity.HasKey(task => task.Id);
            entity.Property(task => task.Id).HasColumnName("id");
            entity.Property(task => task.NotificationEventId).HasColumnName("notification_event_id");
            entity.Property(task => task.RecipientUserId).HasColumnName("recipient_user_id");
            entity.Property(task => task.RecipientEmail).HasColumnName("recipient_email").HasMaxLength(320).IsRequired();
            entity.Property(task => task.TemplateKey).HasColumnName("template_key").HasMaxLength(80).IsRequired();
            entity.Property(task => task.Subject).HasColumnName("subject").HasMaxLength(200).IsRequired();
            entity.Property(task => task.HtmlBody).HasColumnName("html_body").IsRequired();
            entity.Property(task => task.TextBody).HasColumnName("text_body").IsRequired();
            entity.Property(task => task.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(task => task.AttemptCount).HasColumnName("attempt_count");
            entity.Property(task => task.LastError).HasColumnName("last_error").HasMaxLength(1000);
            entity.Property(task => task.CreatedAt).HasColumnName("created_at");
            entity.Property(task => task.UpdatedAt).HasColumnName("updated_at");
            entity.Property(task => task.SentAt).HasColumnName("sent_at");
            entity.Property(task => task.SkippedAt).HasColumnName("skipped_at");
            entity.HasOne(task => task.NotificationEvent)
                .WithMany()
                .HasForeignKey(task => task.NotificationEventId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(task => task.RecipientUser)
                .WithMany()
                .HasForeignKey(task => task.RecipientUserId)
                .OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(task => new { task.Status, task.CreatedAt });
            entity.HasIndex(task => task.NotificationEventId);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");
            entity.HasKey(log => log.Id);
            entity.Property(log => log.Id).HasColumnName("id");
            entity.Property(log => log.ActorUserId).HasColumnName("actor_user_id");
            entity.Property(log => log.ActorName).HasColumnName("actor_name").HasMaxLength(120).IsRequired();
            entity.Property(log => log.ActionType).HasColumnName("action_type").HasMaxLength(80).IsRequired();
            entity.Property(log => log.ObjectType).HasColumnName("object_type").HasMaxLength(80).IsRequired();
            entity.Property(log => log.ObjectId).HasColumnName("object_id");
            entity.Property(log => log.ObjectTitle).HasColumnName("object_title").HasMaxLength(240).IsRequired();
            entity.Property(log => log.Summary).HasColumnName("summary").HasMaxLength(500).IsRequired();
            entity.Property(log => log.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(log => new { log.ObjectType, log.ObjectId, log.CreatedAt });
            entity.HasIndex(log => new { log.ActionType, log.CreatedAt });
            entity.HasIndex(log => new { log.ActorUserId, log.CreatedAt });
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories");
            entity.HasKey(category => category.Id);
            entity.Property(category => category.Id).HasColumnName("id");
            entity.Property(category => category.Name).HasColumnName("name").HasMaxLength(80).IsRequired();
            entity.Property(category => category.Slug).HasColumnName("slug").HasMaxLength(120).IsRequired();
            entity.Property(category => category.SortOrder).HasColumnName("sort_order");
            entity.Property(category => category.CreatedAt).HasColumnName("created_at");
            entity.Property(category => category.UpdatedAt).HasColumnName("updated_at");
            entity.Property(category => category.DeletedAt).HasColumnName("deleted_at");
            entity.Property(category => category.DeletedBy).HasColumnName("deleted_by");
            entity.HasIndex(category => category.Slug).IsUnique().HasFilter("deleted_at IS NULL");
        });

        modelBuilder.Entity<Tag>(entity =>
        {
            entity.ToTable("tags");
            entity.HasKey(tag => tag.Id);
            entity.Property(tag => tag.Id).HasColumnName("id");
            entity.Property(tag => tag.Name).HasColumnName("name").HasMaxLength(80).IsRequired();
            entity.Property(tag => tag.Slug).HasColumnName("slug").HasMaxLength(120).IsRequired();
            entity.Property(tag => tag.Kind).HasColumnName("kind").HasConversion<string>().HasMaxLength(32);
            entity.Property(tag => tag.CreatedAt).HasColumnName("created_at");
            entity.Property(tag => tag.UpdatedAt).HasColumnName("updated_at");
            entity.Property(tag => tag.DeletedAt).HasColumnName("deleted_at");
            entity.Property(tag => tag.DeletedBy).HasColumnName("deleted_by");
            entity.HasIndex(tag => tag.Slug).IsUnique().HasFilter("deleted_at IS NULL");
            entity.HasIndex(tag => new { tag.Kind, tag.Name });
        });

        modelBuilder.Entity<MediaAsset>(entity =>
        {
            entity.ToTable("media_assets");
            entity.HasKey(media => media.Id);
            entity.Property(media => media.Id).HasColumnName("id");
            entity.Property(media => media.FileName).HasColumnName("file_name").HasMaxLength(260).IsRequired();
            entity.Property(media => media.ObjectKey).HasColumnName("object_key").HasMaxLength(400).IsRequired();
            entity.Property(media => media.ThumbnailObjectKey).HasColumnName("thumbnail_object_key").HasMaxLength(400);
            entity.Property(media => media.ContentType).HasColumnName("content_type").HasMaxLength(80).IsRequired();
            entity.Property(media => media.SizeBytes).HasColumnName("size_bytes");
            entity.Property(media => media.CreatedAt).HasColumnName("created_at");
            entity.Property(media => media.UpdatedAt).HasColumnName("updated_at");
            entity.Property(media => media.DeletedAt).HasColumnName("deleted_at");
            entity.Property(media => media.DeletedBy).HasColumnName("deleted_by");
            entity.HasIndex(media => media.ObjectKey).IsUnique();
        });

        modelBuilder.Entity<Column>(entity =>
        {
            entity.ToTable("columns");
            entity.HasKey(column => column.Id);
            entity.Property(column => column.Id).HasColumnName("id");
            entity.Property(column => column.Title).HasColumnName("title").HasMaxLength(160).IsRequired();
            entity.Property(column => column.Slug).HasColumnName("slug").HasMaxLength(160).IsRequired();
            entity.Property(column => column.Summary).HasColumnName("summary").HasMaxLength(500).IsRequired();
            entity.Property(column => column.Visibility).HasColumnName("visibility").HasConversion<string>().HasMaxLength(32);
            entity.Property(column => column.CoverMediaId).HasColumnName("cover_media_id");
            entity.Property(column => column.SortOrder).HasColumnName("sort_order");
            entity.Property(column => column.CreatedAt).HasColumnName("created_at");
            entity.Property(column => column.UpdatedAt).HasColumnName("updated_at");
            entity.Property(column => column.DeletedAt).HasColumnName("deleted_at");
            entity.Property(column => column.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(column => column.CoverMedia).WithMany().HasForeignKey(column => column.CoverMediaId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(column => column.Slug).IsUnique().HasFilter("deleted_at IS NULL");
        });

        modelBuilder.Entity<Moment>(entity =>
        {
            entity.ToTable("moments");
            entity.HasKey(moment => moment.Id);
            entity.Property(moment => moment.Id).HasColumnName("id");
            entity.Property(moment => moment.Markdown).HasColumnName("markdown").HasMaxLength(1000).IsRequired();
            entity.Property(moment => moment.Html).HasColumnName("html").IsRequired();
            entity.Property(moment => moment.IsPinned).HasColumnName("is_pinned");
            entity.Property(moment => moment.ImageMediaId).HasColumnName("image_media_id");
            entity.Property(moment => moment.CreatedAt).HasColumnName("created_at");
            entity.Property(moment => moment.UpdatedAt).HasColumnName("updated_at");
            entity.Property(moment => moment.PublishedAt).HasColumnName("published_at");
            entity.Property(moment => moment.DeletedAt).HasColumnName("deleted_at");
            entity.Property(moment => moment.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(moment => moment.ImageMedia).WithMany().HasForeignKey(moment => moment.ImageMediaId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(moment => new { moment.IsPinned, moment.PublishedAt });
        });

        modelBuilder.Entity<SitePage>(entity =>
        {
            entity.ToTable("site_pages");
            entity.HasKey(page => page.Id);
            entity.Property(page => page.Id).HasColumnName("id");
            entity.Property(page => page.Key).HasColumnName("key").HasMaxLength(80).IsRequired();
            entity.Property(page => page.Title).HasColumnName("title").HasMaxLength(160).IsRequired();
            entity.Property(page => page.Markdown).HasColumnName("markdown").IsRequired();
            entity.Property(page => page.Html).HasColumnName("html").IsRequired();
            entity.Property(page => page.CreatedAt).HasColumnName("created_at");
            entity.Property(page => page.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(page => page.Key).IsUnique();
        });

        modelBuilder.Entity<SiteSettings>(entity =>
        {
            entity.ToTable("site_settings");
            entity.HasKey(settings => settings.Id);
            entity.Property(settings => settings.Id).HasColumnName("id");
            entity.Property(settings => settings.SiteName).HasColumnName("site_name").HasMaxLength(120).IsRequired();
            entity.Property(settings => settings.SiteDescription).HasColumnName("site_description").HasMaxLength(300).IsRequired();
            entity.Property(settings => settings.LogoMediaId).HasColumnName("logo_media_id");
            entity.Property(settings => settings.DefaultOgMediaId).HasColumnName("default_og_media_id");
            entity.Property(settings => settings.FooterText).HasColumnName("footer_text").HasMaxLength(500).IsRequired();
            entity.Property(settings => settings.CopyrightText).HasColumnName("copyright_text").HasMaxLength(300).IsRequired();
            entity.Property(settings => settings.SocialLinksJson).HasColumnName("social_links_json").IsRequired();
            entity.Property(settings => settings.CreatedAt).HasColumnName("created_at");
            entity.Property(settings => settings.UpdatedAt).HasColumnName("updated_at");
            entity.HasOne(settings => settings.LogoMedia).WithMany().HasForeignKey(settings => settings.LogoMediaId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(settings => settings.DefaultOgMedia).WithMany().HasForeignKey(settings => settings.DefaultOgMediaId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<HomeRecommendation>(entity =>
        {
            entity.ToTable("home_recommendations");
            entity.HasKey(recommendation => recommendation.Id);
            entity.Property(recommendation => recommendation.Id).HasColumnName("id");
            entity.Property(recommendation => recommendation.TargetType).HasColumnName("target_type").HasConversion<string>().HasMaxLength(32);
            entity.Property(recommendation => recommendation.TargetId).HasColumnName("target_id");
            entity.Property(recommendation => recommendation.Slot).HasColumnName("slot").HasConversion<string>().HasMaxLength(32);
            entity.Property(recommendation => recommendation.SortOrder).HasColumnName("sort_order");
            entity.Property(recommendation => recommendation.CreatedAt).HasColumnName("created_at");
            entity.Property(recommendation => recommendation.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(recommendation => new { recommendation.Slot, recommendation.SortOrder });
            entity.HasIndex(recommendation => new { recommendation.TargetType, recommendation.TargetId }).IsUnique();
        });

        modelBuilder.Entity<Post>(entity =>
        {
            entity.ToTable("posts");
            entity.HasKey(post => post.Id);
            entity.Property(post => post.Id).HasColumnName("id");
            entity.Property(post => post.Title).HasColumnName("title").HasMaxLength(200).IsRequired();
            entity.Property(post => post.Slug).HasColumnName("slug").HasMaxLength(160).IsRequired();
            entity.Property(post => post.Summary).HasColumnName("summary").HasMaxLength(500).IsRequired();
            entity.Property(post => post.Markdown).HasColumnName("markdown").IsRequired();
            entity.Property(post => post.Html).HasColumnName("html").IsRequired();
            entity.Property(post => post.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(post => post.Visibility).HasColumnName("visibility").HasConversion<string>().HasMaxLength(32);
            entity.Property(post => post.CategoryId).HasColumnName("category_id");
            entity.Property(post => post.ColumnId).HasColumnName("column_id");
            entity.Property(post => post.CoverMediaId).HasColumnName("cover_media_id");
            entity.Property(post => post.ReadMinutes).HasColumnName("read_minutes");
            entity.Property(post => post.LikeCount).HasColumnName("like_count");
            entity.Property(post => post.FavoriteCount).HasColumnName("favorite_count");
            entity.Property(post => post.CreatedAt).HasColumnName("created_at");
            entity.Property(post => post.UpdatedAt).HasColumnName("updated_at");
            entity.Property(post => post.PublishedAt).HasColumnName("published_at");
            entity.Property(post => post.ScheduledPublishAt).HasColumnName("scheduled_publish_at");
            entity.Property(post => post.ContentUpdatedAt).HasColumnName("content_updated_at");
            entity.Property(post => post.DeletedAt).HasColumnName("deleted_at");
            entity.Property(post => post.DeletedBy).HasColumnName("deleted_by");
            entity.HasOne(post => post.Category).WithMany().HasForeignKey(post => post.CategoryId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(post => post.Column).WithMany().HasForeignKey(post => post.ColumnId).OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(post => post.CoverMedia).WithMany().HasForeignKey(post => post.CoverMediaId).OnDelete(DeleteBehavior.SetNull);
            entity.HasIndex(post => post.Slug).IsUnique().HasFilter("deleted_at IS NULL");
            entity.HasIndex(post => post.ColumnId);
            entity.HasIndex(post => new { post.Status, post.Visibility, post.PublishedAt });
            entity.HasIndex(post => new { post.Status, post.ScheduledPublishAt });
        });

        modelBuilder.Entity<PostFavorite>(entity =>
        {
            entity.ToTable("post_favorites");
            entity.HasKey(favorite => new { favorite.UserId, favorite.PostId });
            entity.Property(favorite => favorite.UserId).HasColumnName("user_id");
            entity.Property(favorite => favorite.PostId).HasColumnName("post_id");
            entity.Property(favorite => favorite.CreatedAt).HasColumnName("created_at");
            entity.HasOne(favorite => favorite.User).WithMany().HasForeignKey(favorite => favorite.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(favorite => favorite.Post).WithMany().HasForeignKey(favorite => favorite.PostId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(favorite => new { favorite.UserId, favorite.CreatedAt });
            entity.HasIndex(favorite => new { favorite.PostId, favorite.CreatedAt });
        });

        modelBuilder.Entity<PostLike>(entity =>
        {
            entity.ToTable("post_likes");
            entity.HasKey(like => new { like.UserId, like.PostId });
            entity.Property(like => like.UserId).HasColumnName("user_id");
            entity.Property(like => like.PostId).HasColumnName("post_id");
            entity.Property(like => like.CreatedAt).HasColumnName("created_at");
            entity.HasOne(like => like.User).WithMany().HasForeignKey(like => like.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(like => like.Post).WithMany().HasForeignKey(like => like.PostId).OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(like => new { like.UserId, like.CreatedAt });
            entity.HasIndex(like => new { like.PostId, like.CreatedAt });
        });

        modelBuilder.Entity<PostTag>(entity =>
        {
            entity.ToTable("post_tags");
            entity.HasKey(postTag => new { postTag.PostId, postTag.TagId });
            entity.Property(postTag => postTag.PostId).HasColumnName("post_id");
            entity.Property(postTag => postTag.TagId).HasColumnName("tag_id");
            entity.HasOne(postTag => postTag.Post).WithMany(post => post.Tags).HasForeignKey(postTag => postTag.PostId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(postTag => postTag.Tag).WithMany().HasForeignKey(postTag => postTag.TagId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Comment>(entity =>
        {
            entity.ToTable("comments");
            entity.HasKey(comment => comment.Id);
            entity.Property(comment => comment.Id).HasColumnName("id");
            entity.Property(comment => comment.PostId).HasColumnName("post_id");
            entity.Property(comment => comment.ParentId).HasColumnName("parent_id");
            entity.Property(comment => comment.AuthorUserId).HasColumnName("author_user_id");
            entity.Property(comment => comment.AuthorDisplayName).HasColumnName("author_display_name").HasMaxLength(20).IsRequired();
            entity.Property(comment => comment.Markdown).HasColumnName("markdown").HasMaxLength(1000).IsRequired();
            entity.Property(comment => comment.Html).HasColumnName("html").IsRequired();
            entity.Property(comment => comment.Status).HasColumnName("status").HasConversion<string>().HasMaxLength(32);
            entity.Property(comment => comment.PendingMarkdown).HasColumnName("pending_markdown").HasMaxLength(1000);
            entity.Property(comment => comment.PendingHtml).HasColumnName("pending_html");
            entity.Property(comment => comment.PendingStatus).HasColumnName("pending_status").HasConversion<string>().HasMaxLength(32);
            entity.Property(comment => comment.CreatedAt).HasColumnName("created_at");
            entity.Property(comment => comment.UpdatedAt).HasColumnName("updated_at");
            entity.Property(comment => comment.DeletedAt).HasColumnName("deleted_at");
            entity.Property(comment => comment.DeletedBy).HasColumnName("deleted_by");
            entity.Property(comment => comment.DeleteSource).HasColumnName("delete_source").HasConversion<string>().HasMaxLength(32);
            entity.HasOne(comment => comment.Post).WithMany(post => post.Comments).HasForeignKey(comment => comment.PostId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(comment => comment.Parent).WithMany(comment => comment.Replies).HasForeignKey(comment => comment.ParentId).OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(comment => comment.AuthorUser).WithMany().HasForeignKey(comment => comment.AuthorUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(comment => new { comment.PostId, comment.ParentId, comment.CreatedAt });
            entity.HasIndex(comment => new { comment.Status, comment.CreatedAt });
        });
    }
}
