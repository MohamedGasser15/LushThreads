using LushThreads.Application.Configurations;
using LushThreads.Application.Services;
using LushThreads.Infrastructure.Configurations;
using LushThreads.Infrastructure.Data;
using LushThreads.Web.Configurations;
using Microsoft.AspNetCore.HttpOverrides;
using Stripe;

var builder = WebApplication.CreateBuilder(args);

// Validate critical security configuration at startup (fails fast outside Development/Testing)
OtpService.ResolveHmacKey(builder.Configuration, builder.Environment);
PublicBaseUrlResolver.ValidateConfiguration(builder.Configuration, builder.Environment);

// Add logging (already included by default, but explicit for clarity)
builder.Services.AddLogging();

// Register layer services
builder.Services.AddInfrastructureServices(builder.Configuration);
builder.Services.AddApplicationServices();
builder.Services.AddPresentationServices(builder.Configuration);

var app = builder.Build();

// Configure middleware pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseStatusCodePagesWithReExecute("/Home/Error/{0}");
    app.UseHsts();
    app.UseResponseCompression();
}

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});

app.UseHttpsRedirection();

// Add basic security headers
app.Use(async (context, next) =>
{
    context.Response.Headers.TryAdd("X-Content-Type-Options", "nosniff");
    context.Response.Headers.TryAdd("X-Frame-Options", "SAMEORIGIN");
    context.Response.Headers.TryAdd("Referrer-Policy", "strict-origin-when-cross-origin");
    await next();
});

app.UseStaticFiles();

StripeConfiguration.ApiKey = builder.Configuration.GetSection("Stripe:SecretKey").Get<string>();

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseSession();

app.MapControllerRoute(
    name: "default",
    pattern: "{area=Customer}/{controller=Home}/{action=Home}/{id?}");

app.MapControllerRoute(
    name: "catch-all",
    pattern: "{*url}",
    defaults: new { controller = "Home", action = "Error", statusCode = 404 });

// Seed database
using (var scope = app.Services.CreateScope())
{
    await DbInitializer.InitializeAsync(scope.ServiceProvider);
}

app.Run();