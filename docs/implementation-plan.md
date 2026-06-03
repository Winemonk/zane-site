# Personal Content Blog Platform Implementation Plan

> **For agentic workers:** Implement this plan milestone by milestone. Each milestone must produce runnable, demonstrable, and verifiable software before moving to the next one.

**Goal:** Build a high-quality personal content blog platform with a Nuxt public site, Vue admin console, and .NET 10 API.

**Architecture:** Use a monorepo with separated public frontend, admin frontend, API backend, shared API client, and deployment configuration. The backend uses a simplified Clean Architecture with PostgreSQL, EF Core, Hangfire, Meilisearch, MinIO, JWT authentication, and SignalR notifications.

**Tech Stack:** .NET 10, ASP.NET Core Controllers, EF Core 10, PostgreSQL, Nuxt, Vue, Element Plus, Tailwind CSS, pnpm workspace, Meilisearch, MinIO, Hangfire, Caddy, Docker VPS.

---

## 1. Product Baseline

The product is a personal content platform focused on high-quality reading.

Primary content types:

- Technical tutorials
- Reflective essays
- Column-based tutorial series
- Short-form moment notes

First-release priorities:

- Strong reading experience
- Clear content organization
- Practical writing workflow
- Search and SEO
- Reader accounts
- Article comments, likes, favorites, and notifications
- Safe and maintainable Docker VPS deployment

## 2. Recommended Repository Structure

```text
apps/
  web/                  # Nuxt public site, mounted at /home
  admin/                # Vue + Element Plus admin app, mounted at /admin
  api/                  # .NET 10 solution root or API host folder
    Zane.Api/
    Zane.Application/
    Zane.Domain/
    Zane.Infrastructure/
    Zane.Tests/
packages/
  api-client/           # OpenAPI generated TypeScript client
  ui/                   # shared design tokens and lightweight shared UI
deploy/
  docker-compose.yml
  docker-compose.prod.yml
  Caddyfile
  env.example
docs/
  implementation-plan.md
  verification.md
```

## 3. Cross-Cutting Standards

- Use `Guid` / PostgreSQL `uuid` for core entity primary keys.
- Store all database timestamps in UTC.
- Use `DeletedAt` and `DeletedBy` for soft deletion.
- Public URLs use slug; admin and interaction APIs may use IDs.
- API business routes use `/api/v1`.
- Admin APIs use `/api/v1/admin/*`.
- Health check is `/api/health`.
- SignalR notification hub is `/api/hubs/notifications`.
- Successful API responses return resources directly.
- Error responses use `{ code, message, details, traceId }`.
- Public "load more" APIs use cursor pagination.
- Admin tables use `page/pageSize/total`.
- Markdown source is stored; backend generates sanitized HTML and TOC JSON.
- OpenAPI is the source of truth for generated frontend API types.

## 4. Milestone 1: Foundation

**Goal:** Establish the runnable engineering base: API, database, empty frontends, admin login, migrations, Docker startup.

### Tasks

1. Create the monorepo structure.
   - Add `apps/web`, `apps/admin`, `apps/api`, `packages/api-client`, `packages/ui`, and `deploy`.
   - Configure pnpm workspace for frontend packages.
   - Add solution/projects for `Zane.Api`, `Zane.Application`, `Zane.Domain`, `Zane.Infrastructure`, and `Zane.Tests`.

2. Bootstrap the .NET 10 API.
   - Add ASP.NET Core Controller setup.
   - Add Serilog console/file logging.
   - Add `/api/health`.
   - Add development Swagger/OpenAPI.
   - Add global error response middleware.

3. Add PostgreSQL and EF Core migrations.
   - Configure EF Core 10 with Npgsql.
   - Add initial user/admin/auth tables.
   - Run migrations automatically before API startup.
   - Fail API startup if migration fails.

4. Implement initial admin authentication.
   - Seed one admin from environment variables.
   - Support password login.
   - Issue JWT access token and HttpOnly refresh token.
   - Protect admin shell APIs.

5. Bootstrap empty frontends.
   - Nuxt app mounted at `/home`.
   - Vue + Element Plus admin app mounted at `/admin`.
   - Add empty protected admin layout after login.
   - Add theme token foundation.

6. Add local Docker Compose.
   - Include API, PostgreSQL, web, admin, and Caddy.
   - Configure `/` to redirect to `/home`.
   - Route `/home`, `/admin`, and `/api`.

### Acceptance

- Local services start.
- Docker Compose starts the foundation stack.
- `/api/health` returns healthy.
- Database migrations apply on startup.
- Initial admin is created only if none exists.
- Admin can log into the empty admin app.
- Unauthenticated admin access redirects to login.

## 5. Milestone 2: Content Admin CRUD And Editor

**Goal:** Build the content production workflow for posts, categories, tags, media, and Markdown editing.

### Tasks

1. Implement content taxonomy.
   - Add categories with manual sort.
   - Add normal tags.
   - Add tech tags.
   - Enforce active-name and active-slug uniqueness.
   - Prevent deleting categories with posts.
   - Soft-delete tags and immediately detach them from posts.

2. Implement post data model and admin APIs.
   - Add post type enum: `Tutorial`, `Essay`.
   - Add difficulty enum: `Beginner`, `Intermediate`, `Advanced`.
   - Add status enum: `Draft`, `Published`, `Scheduled`.
   - Add visibility enum: `Public`, `LoginRequired`.
   - Add title, slug, summary, Markdown, HTML, TOC JSON, SEO fields, cover, counts, and timestamps.

3. Implement backend Markdown rendering.
   - Store Markdown source.
   - Generate sanitized HTML.
   - Generate TOC JSON.
   - Compute reading minutes.
   - Disable raw HTML.
   - Support code blocks, tables, quotes, task lists, images, and Mermaid code fences.

4. Implement media library foundation.
   - Add MinIO integration.
   - Upload JPEG, PNG, WebP, and GIF up to 10MB.
   - Synchronously validate, compress, and generate thumbnails.
   - Store original, compressed, and thumbnail URLs.
   - Add media reference tracking.

5. Build the admin post editor.
   - Use a mature Vue Markdown editor component.
   - Add tabs: Basic Info, Content, SEO, Publish Settings.
   - Add large-screen split editor/preview and narrow-screen edit/preview toggle.
   - Add local autosave and unsaved-leave warning.
   - Add media picker with multi-select image insertion.

6. Add basic public post preview.
   - Public site can display a published post by slug.
   - No full reading UI yet.

### Acceptance

- Admin can create, edit, publish, schedule, unpublish, and delete posts.
- Drafts save rendered HTML/TOC but are not publicly accessible.
- Published post updates take effect immediately.
- Categories/tags/tech tags can be maintained.
- Media upload creates compressed and thumbnail variants.
- Markdown preview and backend render broadly match.
- Slug conflict returns stable validation errors.

## 6. Milestone 3: Columns, Moments, And Public Reading Experience

**Goal:** Complete the public content surface and polished reading experience.

### Tasks

1. Implement columns.
   - Add column title, slug, summary, cover, tech tags, visibility, SEO fields.
   - Allow one post to belong to at most one column.
   - Sort column posts by published time.
   - Show associated posts in admin column editor.

2. Implement moments.
   - No title.
   - 1000 characters max.
   - Limited safe Markdown.
   - Optional single image.
   - Save means publish.
   - Support pinning and soft deletion.

3. Build public pages.
   - Home.
   - Blog list.
   - Post detail.
   - Column list.
   - Column detail.
   - Moment timeline.
   - Archive.
   - About page.

4. Build reading components.
   - Breadcrumbs.
   - Desktop sticky TOC.
   - Mobile TOC drawer.
   - Reading progress bar.
   - Back to top.
   - Previous/next posts.
   - Related posts.
   - Login-required badges.

5. Implement Markdown rendering on the public site.
   - Use sanitized backend HTML.
   - Use Shiki styling for code blocks.
   - Add copy button and line numbers.
   - Render Mermaid client-side.
   - Support dark/light code themes.

6. Add theme and responsive behavior.
   - System-following dark mode.
   - Manual theme toggle.
   - Mobile hamburger menu.
   - System font stack.

### Acceptance

- Home shows compact recommendation area, columns, latest posts, and moments.
- Blog list uses compact rows and load more.
- Post detail has TOC, reading progress, code features, Mermaid, related posts, and previous/next.
- Columns list uses list layout.
- Moments use timeline layout.
- Archive defaults to year-folded view with current year expanded.
- About page renders Markdown and structured social links.
- Mobile reading experience is usable.

## 7. Milestone 4: Search And SEO

**Goal:** Add site discovery, SEO output, RSS, sitemap, and slug redirects.

### Tasks

1. Integrate Meilisearch.
   - Use one index for posts, columns, and moments.
   - Use document IDs like `post:{id}`.
   - Include `type`, title, summary, content, visibility, tags, tech tags, and published time.

2. Add search sync jobs.
   - Use Hangfire with PostgreSQL storage.
   - Enqueue sync after publish, update, delete, restore, and visibility changes.
   - Failed sync jobs enter business failed job records.

3. Build search API and page.
   - Return a unified result list with `type`.
   - Support relevance/latest sorting.
   - Support type filter.
   - For moments, title is `"动态"`.
   - For restricted content, unauthenticated users only receive title/summary highlights.

4. Add SEO output.
   - Meta title/description.
   - Open Graph.
   - Structured data.
   - Default OG fallback from site settings.

5. Generate RSS and sitemap caches.
   - Generate after content changes.
   - RSS includes only public published posts.
   - Sitemap excludes login-required content.

6. Implement slug history.
   - Posts and columns only.
   - Old slugs redirect 301 to current slug.
   - Default expiry is 180 days.

### Acceptance

- Search covers posts, columns, and moments.
- Login-required content does not leak body snippets to anonymous users.
- RSS contains only public posts.
- Sitemap excludes restricted content.
- Old post/column slugs redirect during their active history window.
- Meilisearch is not exposed publicly.

## 8. Milestone 5: Reader Accounts And Interaction

**Goal:** Add reader authentication, comments, likes, favorites, account center, banning, and account deletion.

### Tasks

1. Implement reader authentication.
   - Email code login.
   - GitHub OAuth.
   - WeChat website QR login.
   - JWT access token in memory.
   - Refresh token in HttpOnly cookie.
   - OAuth manual binding only; no automatic account merge.

2. Build account center.
   - Profile.
   - Avatar upload.
   - My comments.
   - My favorites.
   - Notification settings placeholder.
   - Login bindings.
   - Account deletion with second confirmation.

3. Implement comments.
   - Articles only.
   - Two levels max.
   - 1000 characters max.
   - Limited safe Markdown.
   - Pending comments visible only to author.
   - Rejected comments hidden from article page but visible in user center.
   - Editing creates a pending version while old approved content remains public.

4. Implement comment moderation.
   - Admin pending queue.
   - Approve, reject, delete, restore admin-deleted comments.
   - Parent comment deletion hides/deletes its replies.
   - Admin-deleted comment trees can be restored.
   - User-deleted comments are not restorable.

5. Implement likes and favorites.
   - Login required.
   - One like and one favorite per user/post.
   - Cancel physically deletes records.
   - Update post count fields transactionally.

6. Implement user status controls.
   - Active, Banned, Deleted.
   - Banned users can log in only to see restricted account state.
   - Banned users cannot view login-required content.
   - Deleted users keep nickname tombstone and old comments show as deleted user.

### Acceptance

- Readers can log in with supported methods.
- Users can comment, reply, edit, delete, like, and favorite according to rules.
- Admin can moderate comments.
- Banning hides historical approved comments and blocks restricted reading.
- Unbanning restores historical approved comments.
- Account deletion removes bindings, notifications, likes, and favorites but keeps old comments as deleted user.

## 9. Milestone 6: Notifications, Email, And Background Jobs

**Goal:** Complete notification workflows and operational job visibility.

### Tasks

1. Integrate SMTP.
   - Send email verification codes.
   - Send comment approval notifications.
   - Send reply notifications.
   - Send scheduled publish success notification to admin.

2. Build email template management.
   - HTML template.
   - Plain text fallback.
   - Whitelisted variables.
   - Preview.
   - Test send to admin email.

3. Implement in-app notifications.
   - Store notification records.
   - Unread count.
   - Mark one as read.
   - Mark all as read.
   - Delete one.
   - Delete read notifications in bulk.

4. Add SignalR.
   - `/api/hubs/notifications`.
   - JWT authenticated connection.
   - Push unread count updates.
   - Do not make comments realtime.

5. Add notification preferences.
   - Verification code emails cannot be disabled.
   - Comment approval email can be disabled.
   - Comment reply email can be disabled.
   - Admin scheduled publish email can be disabled.

6. Build failed job visibility.
   - Save business failed job records with Hangfire job ID.
   - Admin can retry.
   - Admin can mark ignored/handled.

### Acceptance

- Emails send through SMTP.
- Email templates can be edited, previewed, and tested.
- In-app notifications are created for comment approval and replies.
- SignalR updates unread count.
- Email send logs are retained for 90 days.
- Failed jobs can be retried or ignored from admin.

## 10. Milestone 7: Security Governance And Admin Enhancements

**Goal:** Harden the app and complete admin governance features.

### Tasks

1. Add admin second confirmation.
   - Email code required before entering admin.
   - Remember trusted device for 7 days.
   - Trusted device token stored as HttpOnly cookie; server stores hash.

2. Add Cloudflare Turnstile.
   - Email code sending.
   - Comment submission/editing.
   - Fail closed if verification fails.

3. Add rate limiting.
   - Email code by IP + email.
   - Login by IP + account identifier.
   - Comments by IP + user.
   - Likes/favorites by user.
   - Admin login and second confirmation stricter.

4. Add security headers.
   - CSP.
   - HSTS.
   - X-Content-Type-Options.
   - Referrer-Policy.
   - Permissions-Policy.
   - X-Robots-Tag for admin/API.

5. Implement audit logs.
   - Log admin operations.
   - Include actor, object, object name snapshot, summary, IP hash, user agent.
   - No full diff.
   - No deletion from admin.

6. Implement recycle bin.
   - Unified page.
   - Filter by type and deletion time.
   - Restore.
   - Purge with second confirmation.
   - Enforce media reference checks.

7. Add admin productivity features.
   - Batch actions.
   - Admin global search.
   - Protected production Swagger.
   - Protected Hangfire Dashboard.

### Acceptance

- Admin APIs require valid admin and second confirmation.
- Turnstile and rate limits block risky flows.
- Markdown XSS payloads do not execute.
- Admin and API are not indexed.
- Audit logs capture key operations.
- Recycle bin restores and purges according to type rules.
- Protected tooling cannot be accessed anonymously.

## 11. Milestone 8: Import, Export, And Content Assets

**Goal:** Support content portability and manual content export.

### Tasks

1. Add single Markdown import.
   - Parse Front Matter.
   - Create draft.
   - Preserve remote images.
   - Warn for unresolved local images.

2. Add batch Markdown import.
   - Multiple `.md` files.
   - Zip upload.
   - Import report with success, failure, and warning rows.

3. Add zip image ingestion.
   - Resolve relative Markdown image paths.
   - Upload images through media processing.
   - Replace Markdown paths with media URLs.

4. Add single post export.
   - Export zip.
   - Include Markdown.
   - Include referenced images.
   - Prefer original image; fallback to compressed image.
   - Rewrite image links to relative paths.

5. Add full site content export.
   - Include posts, columns, moments, about page, categories, tags, site settings, and media.
   - Comments optional.
   - Exclude notifications and audit logs.
   - Exclude sensitive user data.

### Acceptance

- Single Markdown import creates draft.
- Batch import handles partial failures and reports them.
- Zip images are imported into MinIO and media library.
- Single post export includes usable Markdown and images.
- Full content export creates clear structured zip.

## 12. Milestone 9: Production Deployment

**Goal:** Prepare and verify Docker VPS deployment.

### Tasks

1. Build production Docker configuration.
   - API.
   - Nuxt web.
   - Vue admin.
   - PostgreSQL.
   - Meilisearch.
   - MinIO.
   - Caddy.

2. Configure Caddy production routing.
   - `/` 301 to `/home`.
   - `/home` to Nuxt.
   - `/admin` to admin frontend.
   - `/api` to API.
   - HTTPS automatic issuance.
   - Admin noindex headers.

3. Lock down internal services.
   - MinIO console not public.
   - Meilisearch not public.
   - Public image reads only.

4. Add production environment templates.
   - Database.
   - JWT.
   - SMTP.
   - GitHub OAuth.
   - WeChat OAuth.
   - Turnstile.
   - MinIO.
   - Meilisearch.
   - IP hash salt.

5. Write deployment docs and verification checklist.
   - Startup.
   - Migration.
   - Health check.
   - Login.
   - Media upload.
   - Search.
   - Email.
   - Restricted content.

### Acceptance

- VPS production stack starts.
- HTTPS works.
- Domain paths work.
- `/api/health` works.
- Migrations run before API startup.
- Internal services are not exposed.
- Logs are sufficient for troubleshooting.

## 13. Testing Plan

Backend:

- xUnit.
- FluentAssertions.
- Testcontainers.
- WebApplicationFactory.

Frontend:

- Vitest for logic and API wrappers.
- Playwright for core flows.

Manual verification:

- Required before each milestone completion.
- Use `docs/verification.md` for commands and checklists.

Required coverage:

- Successful API paths.
- Unauthorized failures.
- Permission failures.
- Validation failures.
- Content visibility.
- Comment moderation.
- Admin permissions.
- Media reference protection.
- Search sync behavior.
- Markdown sanitization.

No CI in first release.

## 14. Out Of Scope For First Release

- CI pipeline.
- Redis.
- CDN.
- Automatic backups.
- Full site import.
- Reader password login.
- Reader browsing history.
- Column learning progress.
- Comment realtime updates.
- Infinite nested comments.
- Admin multi-role RBAC.
- Multiple administrators.
- Public status page.
- Performance budget enforcement.
- Full WCAG audit.
- Dynamic generated OG title images.
- Math formula support.
- Comment image upload.
- Markdown public draft preview links.
- Article history/version rollback.
- Redis SignalR backplane.

## 15. Risks And Dependencies

- .NET 10 and EF Core 10 package stability must be checked during scaffolding.
- WeChat website QR login depends on WeChat Open Platform approval.
- MinIO public-read image configuration must be carefully separated from the private console.
- Meilisearch must stay private to Docker internal network.
- Markdown sanitization is security-critical because posts, about page, and comments render user-controlled content.
- JWT refresh token rotation must be implemented carefully to avoid stale token reuse.
- Admin second confirmation must be enforced server-side, not only in the frontend.
- CSP may need iterative tuning because Mermaid, Turnstile, SignalR, and MinIO image URLs all affect it.
- Startup migrations are convenient but risky for destructive future migrations; first release can use them, but later large migrations may need manual approval.
- Search indexing is eventually consistent; UI should tolerate small delays after content changes.

## 16. Recommended Execution Order

Start with Milestones 1-3 as the first delivery phase. That produces a working content site where the admin can write and publish real content.

Then implement Milestone 4 so content discovery and SEO are in place.

After that, implement Milestones 5-7 to add reader accounts, interaction, notification, and security governance.

Finish with Milestones 8-9 for content portability and production deployment.

Do not begin a later milestone until the current milestone is runnable, demonstrable, and verified.
