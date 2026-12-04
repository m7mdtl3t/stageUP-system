using VivuqeQRSystem.Data;
using VivuqeQRSystem.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using VivuqeQRSystem.Authorization;
using Microsoft.Extensions.FileProviders;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
});
builder.Services.AddSignalR();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<VivuqeQRSystem.Services.IAuditService, VivuqeQRSystem.Services.AuditService>();
builder.Services.AddScoped<VivuqeQRSystem.Services.IGuestCheckInService, VivuqeQRSystem.Services.GuestCheckInService>();
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
    
builder.Services.AddAuthentication(Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Events.OnValidatePrincipal = async context =>
        {
            var issuedUtc = context.Properties.IssuedUtc;

            var idValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            if (!int.TryParse(idValue, out var userId))
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == userId);
            if (user == null || !user.IsActive)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync();
                return;
            }

            var identity = context.Principal?.Identity as ClaimsIdentity;
            if (identity == null)
                return;

            foreach (var claim in identity.FindAll(ClaimTypes.Role).ToList())
                identity.RemoveClaim(claim);
            foreach (var claim in identity.FindAll(AppPermissions.ClaimType).ToList())
                identity.RemoveClaim(claim);
            foreach (var claim in identity.FindAll("FullName").ToList())
                identity.RemoveClaim(claim);

            identity.AddClaim(new Claim(ClaimTypes.Role, user.Role));
            identity.AddClaim(new Claim("FullName", string.IsNullOrWhiteSpace(user.FullName) ? user.Username : user.FullName));
            identity.AddClaims(AppPermissions.CreateClaims(user));

            if (!issuedUtc.HasValue || DateTimeOffset.UtcNow - issuedUtc.Value >= TimeSpan.FromMinutes(5))
            {
                context.Properties.IssuedUtc = DateTimeOffset.UtcNow;
                context.ShouldRenew = true;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(AppPermissions.FinanceAddPolicy, policy =>
        policy.RequireAssertion(context => AppPermissions.Has(context.User, AppPermissions.FinanceAdd)));
    options.AddPolicy(AppPermissions.FinanceViewPolicy, policy =>
        policy.RequireAssertion(context => AppPermissions.Has(context.User, AppPermissions.FinanceView)));
    options.AddPolicy(AppPermissions.FinanceManagePolicy, policy =>
        policy.RequireAssertion(context => AppPermissions.Has(context.User, AppPermissions.FinanceManage)));
});

// Add Data Protection for persistent keys
var keysPath = builder.Environment.IsDevelopment() 
    ? Path.Combine(Directory.GetCurrentDirectory(), "keys") 
    : "/data/keys";
Directory.CreateDirectory(keysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysPath));

// Configure Kestrel - use environment variable in production, fallback to 5002 for development
if (builder.Environment.IsDevelopment())
{
    builder.WebHost.UseUrls("http://0.0.0.0:5002");
}

// Configure DB Connection
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");

if (builder.Environment.IsProduction())
{
    // Use the persistent volume path in production
    connectionString = "Data Source=/data/vivuqe.db";
}
else if (string.IsNullOrEmpty(connectionString))
{
    // Fallback for dev
    connectionString = "Data Source=vivuqe.db";
}

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlite(connectionString));


var app = builder.Build();

// Apply migrations and seed data on startup
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    
    // Try to apply migrations, fallback to EnsureCreated for existing databases
    try
    {
        db.Database.Migrate();
    }
    catch (Exception ex)
    {
        app.Logger.LogCritical(ex, "Database migration failed.");
        throw;
    }

    var seedEnabled = app.Configuration.GetValue<bool?>("SeedOnStartup") ?? false;
    var isDev = app.Environment.IsDevelopment();
    if (seedEnabled && isDev && !db.Seniors.Any())
    {
        var senior = new Senior
        {
            Name = "Sample Senior",
            NumberOfGuests = 3,
            Guests = new List<Guest>
            {
                new Guest { Name = "Guest 1" },
                new Guest { Name = "Guest 2" },
                new Guest { Name = "Guest 3" }
            }
        };
        db.Seniors.Add(senior);
        db.SaveChanges();
    }

    // Provisioning is opt-in and reads credentials only from the process environment.
    var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();
    var bootstrapAdminEmail = Environment.GetEnvironmentVariable("VIVUQE_ADMIN_EMAIL");
    var bootstrapAdminPassword = Environment.GetEnvironmentVariable("VIVUQE_ADMIN_PASSWORD");
    var hasBootstrapCredentials = !string.IsNullOrWhiteSpace(bootstrapAdminEmail)
        && !string.IsNullOrWhiteSpace(bootstrapAdminPassword);

    if (hasBootstrapCredentials && !db.Users.Any(u => u.Role == "Admin"))
    {
        var adminUser = new User
        {
            FullName = bootstrapAdminEmail!.Trim(),
            Username = bootstrapAdminEmail.Trim(),
            Role = "Admin",
            IsActive = true,
            CanAddFinance = true,
            CanViewFinance = true,
            CanManageFinance = true
        };
        adminUser.Password = passwordHasher.HashPassword(adminUser, bootstrapAdminPassword!);
        db.Users.Add(adminUser);
        db.SaveChanges();
    }
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
    app.UseHttpsRedirection();
}
app.UseRouting();

app.UseAuthentication();
app.Use(async (context, next) =>
{
    if (context.User.IsInRole("FoodTruck"))
    {
        var action = context.GetEndpoint()?.Metadata
            .GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>();
        var path = context.Request.Path.Value;
        var isWorkstationAsset = path is "/css/food-truck.css" or "/js/food-truck.js"
            or "/lib/bootstrap/dist/css/bootstrap.rtl.min.css";
        if (!isWorkstationAsset && action?.ControllerName != "FoodTruck" &&
            !(action?.ControllerName == "Account" && action.ActionName == "Logout"))
        {
            if (HttpMethods.IsGet(context.Request.Method) &&
                (context.Request.Path == "/" || context.Request.Path == "/Account/Login"))
                context.Response.Redirect(context.Request.PathBase + "/FoodTruck/Workstation");
            else
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
    }

    await next(context);
});
app.UseStaticFiles();

// Event logos are uploaded at runtime. In production they must live on the
// persistent Fly volume so they survive restarts and new deployments.
if (!app.Environment.IsDevelopment())
{
    var eventLogosPath = "/data/uploads/events";
    Directory.CreateDirectory(eventLogosPath);
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(eventLogosPath),
        RequestPath = "/images/events"
    });
}

app.UseAuthorization();

// Custom route for SAS Fun Day landing page
app.MapControllerRoute(
    name: "sasfunday",
    pattern: "25JunSchoolFunDay",
    defaults: new { controller = "Invitations", action = "SasFunDay" });

app.MapHub<VivuqeQRSystem.Hubs.AttendanceHub>("/attendanceHub");

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
