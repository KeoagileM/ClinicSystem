using Clinic360.Services;
using Microsoft.AspNetCore.Authentication.Cookies;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();

// 1. Register our Database Service
builder.Services.AddSingleton<DatabaseService>();

// 2. Register Cookie Authentication (THIS IS WHAT WAS MISSING)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Login";
        options.ExpireTimeSpan = TimeSpan.FromHours(2);
    });

var app = builder.Build();

// Force database creation and seeding
var dbService = app.Services.GetRequiredService<DatabaseService>();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

// 3. Enable Authentication & Authorization in the pipeline
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Account}/{action=Login}/{id?}");

app.Run();