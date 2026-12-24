using Hrms.Assets;
using Hrms.Assets.Application.Abstractions;
using Hrms.Audit;
using Hrms.Audit.Application.Abstractions;
using Hrms.Calendar;
using Hrms.Calendar.Application.Abstractions;
using Hrms.Employees;
using Hrms.Employees.Application.Abstractions;
using Hrms.Identity;
using Hrms.Identity.Domain.Entities;
using Hrms.Leave;
using Hrms.Leave.Application.Abstractions;
using Hrms.Attendance.Contracts;
using Hrms.Attendance;
using Hrms.Attendance.Application.Abstractions;
using Hrms.Notifications;
using Hrms.Payroll;
using Hrms.Notifications.Application.Abstractions;
using Hrms.Reports;
using Hrms.Settings;
using Hrms.Settings.Application.Abstractions;
using Hrms.Persistence;
using Hrms.Persistence.Interceptors;
using Hrms.Persistence.Seed;
using Hrms.Shared.Abstractions;
using Hrms.Shared.Infrastructure;
using Hrms.Web.Infrastructure;
using Hrms.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Database & Persistence
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

builder.Services.AddScoped<AuditableEntityInterceptor>();
builder.Services.AddScoped<AuditLogInterceptor>();

builder.Services.AddDbContext<HrmsDbContext>(options =>
{
    options.UseSqlServer(connectionString);
});

// Identity Core & Cookie Auth
builder.Services.AddIdentity<ApplicationUser, ApplicationRole>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;

    // Password policy (applies when a password is set; existing ones keep working)
    options.Password.RequiredLength = PasswordRules.MinLength;
    options.Password.RequireDigit = true;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequiredUniqueChars = 4;

    // Lockout settings (5 failed attempts)
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;
})
.AddEntityFrameworkStores<HrmsDbContext>()
.AddDefaultTokenProviders()
.AddSignInManager<HrmsSignInManager>()
.AddPasswordValidator<Hrms.Web.Infrastructure.PublishedPasswords>();

// Check the account on every request: a deactivated user, an employee who left or a changed
// role takes effect immediately instead of when the cookie is next refreshed.
builder.Services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.Zero);

// Slow down password guessing from one address
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
        await context.HttpContext.Response.WriteAsync("Too many attempts. Please wait a minute and try again.", token);
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
});

// Only proxies listed in configuration may set the client address
var knownProxies = builder.Configuration.GetSection("ReverseProxy:KnownProxies").Get<string[]>() ?? [];
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
    foreach (var proxy in knownProxies)
    {
        options.KnownProxies.Add(IPAddress.Parse(proxy));
    }
});

// Custom claims factory to load permission claims and employeeId into the cookie
builder.Services.AddScoped<IUserClaimsPrincipalFactory<ApplicationUser>, ApplicationUserClaimsPrincipalFactory>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.LoginPath = "/Account/Login";
    options.LogoutPath = "/Account/Logout";
    options.AccessDeniedPath = "/Account/AccessDenied";
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = true;
});

// Dynamic Permission-based Authorization
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// Shared infrastructure services
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<IClock, SystemClock>();
builder.Services.AddSingleton<LeaveDocumentStore>();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddSingleton<IFileStore, LocalFileStore>();

// Data Protection (persist keys to disk)
var keysFolder = builder.Configuration["DataProtection:KeysFolder"] ?? "keys";
var keysPath = Path.IsPathRooted(keysFolder) ? keysFolder : Path.Combine(builder.Environment.ContentRootPath, keysFolder);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath))
    .SetApplicationName("HRMS");

// Account emails (password reset). Off until Email and App:PublicBaseUrl are configured.
builder.Services.AddSingleton<Hrms.Web.Infrastructure.AccountEmailSender>();
builder.Services.Configure<Microsoft.AspNetCore.Identity.DataProtectionTokenProviderOptions>(
    options => options.TokenLifespan = TimeSpan.FromHours(1));

// Identity module services
builder.Services.AddIdentityModule();

// Employees module services
builder.Services.AddScoped<IEmployeesDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddEmployeesModule();

// Settings module services
builder.Services.AddScoped<ISettingsDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddSettingsModule();

// Audit module services
builder.Services.AddScoped<IAuditDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddAuditModule();

// Calendar module services
builder.Services.AddScoped<ICalendarDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddCalendarModule();

// Assets module services
builder.Services.AddScoped<IAssetsDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddAssetsModule();

// Leave module services
builder.Services.AddScoped<ILeaveDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddLeaveModule();

// Attendance module services
builder.Services.AddScoped<IAttendanceDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddAttendanceModule();

// Payroll module services
builder.Services.AddScoped<Hrms.Payroll.Application.Abstractions.IPayrollDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddPayrollModule();

// Notifications module services
builder.Services.AddScoped<INotificationsDbContext>(sp => sp.GetRequiredService<HrmsDbContext>());
builder.Services.AddNotificationsModule();
// Later registration wins: in-app notifications are also emailed when email is configured.
builder.Services.AddScoped<Hrms.Notifications.Contracts.INotificationSender, Hrms.Web.Infrastructure.EmailingNotificationSender>();

// Reports module services
builder.Services.AddReportsModule();

// Seeder
builder.Services.AddScoped<IdentitySeeder>();

// MVC Controllers with Views
builder.Services.AddControllersWithViews(options => options.Filters.Add<Hrms.Web.Infrastructure.QueryRangeFilter>());

var app = builder.Build();

// Migration & seeding: automatic in Development, by the --seed-only command elsewhere
var seedOnly = args.Contains("--seed-only");
if (seedOnly || app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var services = scope.ServiceProvider;
    var logger = services.GetRequiredService<ILogger<Program>>();
    try
    {
        var dbContext = services.GetRequiredService<HrmsDbContext>();
        await dbContext.Database.MigrateAsync();

        var seeder = services.GetRequiredService<IdentitySeeder>();
        await seeder.SeedAsync(includeDemoData: app.Environment.IsDevelopment());
    }
    catch (Exception ex) when (!seedOnly)
    {
        logger.LogWarning(ex, "Database migration/seeding was skipped or database is not reachable at startup.");
    }
}

using (var scope = app.Services.CreateScope())
{
    try
    {
        var reader = scope.ServiceProvider.GetRequiredService<Hrms.Settings.Contracts.ISettingsReader>();
        SystemClock.UseTimeZone(await reader.GetStringAsync(Hrms.Settings.Contracts.SettingKeys.CompanyTimezone));
    }
    catch (Exception ex)
    {
        scope.ServiceProvider.GetRequiredService<ILogger<Program>>()
            .LogWarning(ex, "Company time zone could not be read; using the default.");
    }
}

if (seedOnly)
{
    Console.WriteLine("Database seeding finished.");
    return;
}

// HTTP request pipeline
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// With no proxy listed the middleware must stay off: empty lists would trust every sender.
if (knownProxies.Length > 0)
{
    app.UseForwardedHeaders();
}
app.UseSecurityHeaders(app.Environment.IsDevelopment());
app.UseHttpsRedirection();
app.UseStaticFiles(new StaticFileOptions { OnPrepareResponse = SecurityHeaders.HardenUpload });

app.UseRouting();
app.UseRateLimiter();

app.UseAuthentication();

// An account holding a temporary password can only change it or sign out.
app.Use(async (context, next) =>
{
    if (context.User.HasClaim(c => c.Type == Hrms.Shared.Constants.AccountClaims.MustChangePassword) &&
        !context.Request.Path.StartsWithSegments("/Account/ChangePassword") &&
        !context.Request.Path.StartsWithSegments("/Account/Logout") &&
        !context.Request.Path.StartsWithSegments("/Home/Error"))
    {
        context.Response.Redirect("/Account/ChangePassword");
        return;
    }

    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
