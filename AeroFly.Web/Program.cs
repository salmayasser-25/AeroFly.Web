using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using AeroFly.Web.Data;
using AeroFly.Web.Repository;
using AeroFly.Web.Repository.IRepository;
using AeroFly.Web.Services;
using Rotativa.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

// ==================== ADD SERVICES ====================
builder.Services.AddControllersWithViews();

// Database Context
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Dependency Injection
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IEmailService, EmailService>();
builder.Services.AddScoped<IStripeService, StripeService>(); // ✅ Register Stripe Service

// ==================== AUTHENTICATION ====================
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Identity/Account/Login";
        options.LogoutPath = "/Identity/Account/Logout";
        options.AccessDeniedPath = "/Identity/Account/AccessDenied";
        options.Cookie.Name = "AeroFly.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.None;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;
        options.ReturnUrlParameter = "returnUrl";
    });

// ==================== APP BUILD ====================
var app = builder.Build();

// ==================== ERROR HANDLING ====================
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}
else
{
    app.UseDeveloperExceptionPage();
}

// ==================== MIDDLEWARE ====================
app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

// ==================== ROUTE CONFIGURATION ====================
// Route for Areas (Admin, Identity, User)
app.MapControllerRoute(
    name: "areas",
    pattern: "{area:exists}/{controller=Home}/{action=Index}/{id?}");

// Default route - goes to User Area Home page
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}",
    defaults: new { area = "User", controller = "Home", action = "Index" });

// ==================== DATABASE INITIALIZER ====================
using (var scope = app.Services.CreateScope())
{
    await DbInitializer.InitializeAsync(scope.ServiceProvider);
}

// ==================== ROTATIVA ====================
RotativaConfiguration.Setup(app.Environment.WebRootPath, "Rotativa");
app.UseRotativa();

// ==================== RUN ====================
app.Run();