# 个人内容博客平台建设方案

## Summary
建设一个前后端分离的个人内容博客平台，定位为内容博客，包含公开前台、后台管理、读者账号体系、评论互动、独立搜索和 Docker VPS 部署。

技术路线固定为：前台 `Nuxt`，后台 `Vue SPA`，后端 `ASP.NET Core Web API`，数据库 `PostgreSQL`，搜索 `Meilisearch`，图片/附件使用对象存储。

## Key Changes
- 前台站点：
  - 首页、文章列表、文章详情、专栏页、动态时间线、标签/分类页、搜索页、登录页。
  - 风格采用克制技术博客：阅读优先、结构清楚、SEO 友好。
  - Nuxt 负责 SSR/SEO、站点地图、Open Graph、RSS。

- 后台管理：
  - 单管理员首版，预留角色字段。
  - 管理文章、专栏、动态、标签、评论、用户、媒体资源、站点配置。
  - Markdown 编辑器支持预览、封面图、摘要、目录、代码高亮、发布/草稿状态。

- 后端与数据：
  - ASP.NET Core 提供 REST API。
  - PostgreSQL 存储用户、文章、专栏、动态、评论、标签、媒体元数据。
  - Meilisearch 同步文章、专栏、动态索引。
  - 对象存储保存图片、附件，数据库只保存 URL 和元信息。

- 账号与互动：
  - 支持 GitHub、微信、邮箱登录。
  - 首版支持读者资料、评论、点赞。
  - 需要账号绑定/合并逻辑，避免同一用户多登录源产生多个身份。

## Public Interfaces
- 内容 API：
  - `GET /api/posts`
  - `GET /api/posts/{slug}`
  - `GET /api/columns`
  - `GET /api/columns/{slug}`
  - `GET /api/moments`
  - `GET /api/tags`
  - `GET /api/search`

- 互动 API：
  - `POST /api/comments`
  - `GET /api/posts/{id}/comments`
  - `POST /api/likes`
  - `DELETE /api/likes/{targetId}`

- 认证 API：
  - `GET /api/auth/github`
  - `GET /api/auth/wechat`
  - `POST /api/auth/email/login`
  - `POST /api/auth/logout`
  - `GET /api/me`

- 管理 API：
  - `/api/admin/posts`
  - `/api/admin/columns`
  - `/api/admin/moments`
  - `/api/admin/comments`
  - `/api/admin/users`
  - `/api/admin/media`
  - `/api/admin/settings`

## Implementation Phases
1. 基础工程
   - 初始化 monorepo 或多项目结构。
   - 建立 `frontend-public`、`frontend-admin`、`backend-api`、`deploy`。
   - 配置 Docker Compose：API、PostgreSQL、Meilisearch、反向代理。
   - 建立环境变量、日志、健康检查。

2. 内容核心 MVP
   - 建立文章、专栏、动态、标签、媒体数据模型。
   - 完成后台 Markdown 写作、草稿、发布、编辑、删除。
   - 完成前台文章阅读、专栏聚合、动态时间线。
   - 接入对象存储上传。

3. 账号与互动
   - 接入 GitHub、微信、邮箱登录。
   - 实现用户身份绑定。
   - 实现评论、点赞、评论审核开关。
   - 后台支持用户和评论管理。

4. 搜索与发现
   - 接入 Meilisearch。
   - 内容发布/更新/删除时同步索引。
   - 前台支持文章、专栏、动态统一搜索。
   - 增加标签、分类、相关文章入口。

5. SEO 与生产部署
   - Nuxt 配置 SSR、sitemap、RSS、Open Graph。
   - Docker VPS 部署脚本。
   - 配置 HTTPS、反向代理、数据库备份、对象存储备份策略。
   - 增加基础访问统计和错误日志。

## Test Plan
- 后端单元测试：
  - 内容发布状态、slug 唯一性、评论权限、账号绑定、搜索索引同步。
- 后端集成测试：
  - PostgreSQL 数据读写、OAuth 登录回调、对象存储上传、Meilisearch 查询。
- 前台测试：
  - 首页、文章详情、专栏页、动态页、搜索页 SEO 元信息正确。
  - 未登录用户可阅读，登录用户可评论/点赞。
- 后台测试：
  - 管理员可创建草稿、发布文章、上传图片、管理评论。
  - 非管理员不能访问管理 API。
- 部署验证：
  - Docker Compose 一键启动。
  - HTTPS、API 健康检查、数据库迁移、搜索服务均可用。

## Assumptions
- 首版采用分阶段 MVP，不一次性实现完整社区能力。
- 读者账号首版支持 GitHub、微信、邮箱，但不做关注、私信、通知中心。
- 后台首版只有站长管理员，数据结构预留角色扩展。
- 搜索首版使用 Meilisearch，不使用 PostgreSQL 全文搜索作为主搜索。
- 网站主语言默认中文，后续可扩展英文或多语言。
