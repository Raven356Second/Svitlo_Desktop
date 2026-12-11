using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Svitlo_Api.Data;
using Svitlo_Api.Dto;
using Svitlo_Api.Endpoints;
using Svitlo_Api.Helpers;
using Svitlo_Api.Infrastructure;
using Svitlo_Api.Services;
using Svitlo_Api.Services.Interfaces;

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = RequestLimitsOptions.MaxBodyBytes);
builder.Services.Configure<IISServerOptions>(options => options.MaxRequestBodySize = RequestLimitsOptions.MaxBodyBytes);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddDbContext<SvitloDbContext>((services, options) =>
    options.UseSqlServer(DatabaseSetupHelper.GetConnectionString(services.GetRequiredService<IConfiguration>())));

builder.Services.AddOptions<JwtOptions>().BindConfiguration("Jwt");
builder.Services.AddSingleton(services => JwtSigningKey.FromConfiguration(
    services.GetRequiredService<IConfiguration>(),
    services.GetRequiredService<IHostEnvironment>(),
    services.GetRequiredService<ILoggerFactory>().CreateLogger<JwtSigningKey>()));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<JwtSigningKey, IOptions<JwtOptions>>((bearer, signingKey, jwt) =>
    {
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Value.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Value.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey.Key,
            ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 },
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddSvitloRateLimits();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DatabaseExceptionHandler>();

builder.Services.AddSingleton<IPasswordHasher<Account>, PasswordHasher<Account>>();
builder.Services.AddSingleton<AccessTokenIssuer>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<ScheduleSubmissionService>();
builder.Services.AddScoped<ScheduleQueryService>();
builder.Services.AddScoped<UserSettingsService>();
builder.Services.AddScoped<RetentionPruner>();
builder.Services.AddSingleton<ISchemaVerifier, SchemaVerifier>();
builder.Services.AddSingleton<DatabaseStatus>();
builder.Services.AddHostedService<RetentionPruningService>();
builder.Services.AddOptions<AnthropicOptions>().BindConfiguration(AnthropicOptions.SectionName);
builder.Services.AddSingleton<IAskModel, ClaudeAskModel>();
builder.Services.AddScoped<AskService>();
builder.Services.AddSingleton<AskQuota>();

WebApplication app = builder.Build();

DatabaseSetupHelper.LogTarget(app.Configuration, app.Logger);
if (args.Length > 0 && args[0] == PasswordResetCommand.Name)
{
    return await PasswordResetCommand.RunAsync(app.Services, args);
}

// Fails fast outside Development when no signing key is configured.
app.Services.GetRequiredService<JwtSigningKey>();
if (!app.Services.GetRequiredService<IAskModel>().IsConfigured)
{
    app.Logger.LogWarning("No Anthropic API key is configured (Anthropic:ApiKey). Ask answers 503; everything else works.");
}

if (app.Environment.IsDevelopment())
{
    await DatabaseSetupHelper.MigrateAsync(app.Services, CancellationToken.None);
}
else
{
    app.UseHsts();
}

app.UseExceptionHandler();
app.UseMiddleware<HttpsOnlyMiddleware>();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseMiddleware<DatabaseGateMiddleware>();

app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapScheduleEndpoints();
app.MapSettingsEndpoints();
app.MapAskEndpoints();

await app.RunAsync();
return 0;

/// <summary>Exposed to <c>WebApplicationFactory</c> in the tests.</summary>
public partial class Program
{
}
