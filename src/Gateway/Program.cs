
using System.Net;
using Gateway.Services;

var builder = WebApplication.CreateBuilder(args);
// Auth0 JWT authentication
var auth0Domain = Environment.GetEnvironmentVariable("AUTH0_DOMAIN")
    ?? "dev-kk4lbk0lmlpz4tv5.us.auth0.com";

var auth0Audience = Environment.GetEnvironmentVariable("AUTH0_AUDIENCE")
    ?? "https://car-rental-api";

builder.Services
    .AddAuthentication(Microsoft.AspNetCore.Authentication.JwtBearer.JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.Authority = $"https://{auth0Domain}/";
        options.Audience = auth0Audience;
        options.RequireHttpsMetadata = true;

        options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = $"https://{auth0Domain}/",
            ValidateAudience = true,
            ValidAudience = auth0Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidAlgorithms = new[] { Microsoft.IdentityModel.Tokens.SecurityAlgorithms.RsaSha256 },
            ClockSkew = TimeSpan.FromSeconds(60)
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
builder.WebHost.UseUrls($"http://+:{port}");

builder.Services.AddHttpContextAccessor();
builder.Services.AddTransient<ForwardBearerTokenHandler>();

var carsUrl = Environment.GetEnvironmentVariable("CARS_SERVICE_URL") ?? "http://localhost:8070";
var rentalUrl = Environment.GetEnvironmentVariable("RENTAL_SERVICE_URL") ?? "http://localhost:8060";
var paymentUrl = Environment.GetEnvironmentVariable("PAYMENT_SERVICE_URL") ?? "http://localhost:8050";

builder.Services.AddHttpClient("cars", c =>
{
    c.BaseAddress = new Uri(carsUrl);
    c.Timeout = TimeSpan.FromSeconds(10);
}).AddHttpMessageHandler<ForwardBearerTokenHandler>();

builder.Services.AddHttpClient("rental", c =>
{
    c.BaseAddress = new Uri(rentalUrl);
    c.Timeout = TimeSpan.FromSeconds(10);
}).AddHttpMessageHandler<ForwardBearerTokenHandler>();

builder.Services.AddHttpClient("payment", c =>
{
    c.BaseAddress = new Uri(paymentUrl);
    c.Timeout = TimeSpan.FromSeconds(10);
}).AddHttpMessageHandler<ForwardBearerTokenHandler>();

builder.Services.AddScoped(sp =>
{
    var factory = sp.GetRequiredService<IHttpClientFactory>();
    return new GatewayOrchestrator(
        factory.CreateClient("cars"),
        factory.CreateClient("rental"),
        factory.CreateClient("payment"));
});

builder.Services.AddControllers();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();

app.Use(async (context, next) =>
{
    try
    {
        await next();
    }
    catch (PaymentServiceUnavailableException)
    {
        if (context.Response.HasStarted)
            throw;

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "Payment Service unavailable"
        });
    }
    catch (HttpRequestException ex)
        when (!context.RequestAborted.IsCancellationRequested &&
              (ex.StatusCode == null || (int)ex.StatusCode >= 500))
    {
        if (context.Response.HasStarted)
            throw;

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "A dependent service is unavailable"
        });
    }
    catch (TaskCanceledException)
        when (!context.RequestAborted.IsCancellationRequested)
    {
        if (context.Response.HasStarted)
            throw;

        context.Response.Clear();
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        await context.Response.WriteAsJsonAsync(new
        {
            message = "A dependent service timed out"
        });
    }
});

app.MapControllers();

app.MapGet("/manage/health", () => Results.Ok()).AllowAnonymous();

app.Run();
