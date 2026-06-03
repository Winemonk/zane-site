using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using Zane.Api;
using Zane.Api.Auth;
using Zane.Api.Content;
using Zane.Api.Email;
using Zane.Api.Hubs;
using Zane.Api.Operations;
using Zane.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var postgresConnectionString = builder.Configuration.GetConnectionString("Postgres");
var hangfireConnectionString = builder.Configuration.GetConnectionString("Hangfire");
if (string.IsNullOrWhiteSpace(hangfireConnectionString))
{
    hangfireConnectionString = postgresConnectionString;
}

var jwtSigningKey = builder.Configuration["Jwt:SigningKey"];
if (string.IsNullOrWhiteSpace(jwtSigningKey))
{
    jwtSigningKey = "zane-site-development-signing-key-change-before-production";
}

builder.Services.AddControllers();
builder.Services.AddSignalR();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddSingleton<JwtTokenService>();
builder.Services.AddSingleton<RefreshTokenService>();
builder.Services.AddSingleton<MarkdownRenderer>();
builder.Services.AddScoped<VerificationEmailService>();
builder.Services.AddScoped<CommentNotificationEmailService>();
builder.Services.AddScoped<EmailDeliveryService>();
builder.Services.AddScoped<EmailDeliveryCleanupService>();
builder.Services.AddScoped<NotificationPushService>();
builder.Services.AddScoped<ScheduledPostPublisher>();
builder.Services.AddSingleton<LocalMediaStore>();
builder.Services.AddSingleton<IBackgroundJobOperations, HangfireBackgroundJobOperations>();
if (!string.IsNullOrWhiteSpace(hangfireConnectionString))
{
    builder.Services.AddHangfire(configuration => configuration
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings()
        .UsePostgreSqlStorage(options => options.UseNpgsqlConnection(hangfireConnectionString)));
    builder.Services.AddHangfireServer();
    builder.Services.AddSingleton<IEmailDeliveryScheduler, HangfireEmailDeliveryScheduler>();
}
else
{
    builder.Services.AddSingleton<IEmailDeliveryScheduler, NoopEmailDeliveryScheduler>();
}

builder.Services.AddSingleton<IUserIdProvider, SubClaimUserIdProvider>();
builder.Services.TryAddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                var accessToken = context.Request.Query["access_token"];
                var path = context.HttpContext.Request.Path;
                if (!string.IsNullOrWhiteSpace(accessToken) &&
                    path.StartsWithSegments("/api/hubs/notifications"))
                {
                    context.Token = accessToken;
                }

                return Task.CompletedTask;
            }
        };
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "zane-site",
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "zane-site",
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSigningKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();
app.MapGet("/media/{**objectKey}", (string objectKey, LocalMediaStore mediaStore) =>
{
    var stream = mediaStore.OpenRead(objectKey);
    if (stream is null)
    {
        return Results.NotFound();
    }

    return Results.File(stream, GetMediaContentType(objectKey));
}).AllowAnonymous();
app.MapControllers();
app.MapHub<NotificationHub>("/api/hubs/notifications");

await app.ApplyMigrationsAndSeedAsync();

if (!string.IsNullOrWhiteSpace(hangfireConnectionString))
{
    var recurringJobManager = app.Services.GetRequiredService<IRecurringJobManager>();
    recurringJobManager.AddOrUpdate<ScheduledPostPublisher>(
        "scheduled-post-publisher",
        publisher => publisher.PublishDueAsync(),
        Cron.Minutely);
    recurringJobManager.AddOrUpdate<EmailDeliveryCleanupService>(
        "email-delivery-cleanup",
        cleanup => cleanup.CleanupAsync(),
        Cron.Daily);
}

app.Run();

static string GetMediaContentType(string objectKey)
{
    return Path.GetExtension(objectKey).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        _ => "application/octet-stream"
    };
}

public partial class Program;
