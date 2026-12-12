using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using EcommerceStore.Infrastructure;
using EcommerceStore.Models;
using EcommerceStore.Repositories;
using EcommerceStore.Repositories.Interfaces;
using EcommerceStore.Services;
using EcommerceStore.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using EcommerceStore.Jobs;
using Hangfire;
using Hangfire.InMemory;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// Logging (Serilog)
// ---------------------------------------------------------------------------
var logConfig = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console(theme: AnsiConsoleTheme.Code);

if (builder.Environment.IsDevelopment())
    logConfig.WriteTo.File("logs/ecommerce-.txt", rollingInterval: RollingInterval.Day)
             .WriteTo.Seq("http://localhost:5341");

Log.Logger = logConfig.CreateLogger();

// ---------------------------------------------------------------------------
// Database (unchanged: SQL Server in Development, SQLite elsewhere)
// ---------------------------------------------------------------------------
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddDbContext<ApplicationDbContext, SqlServerDbContext>(options =>
        options.UseSqlServer(builder.Configuration.GetConnectionString("SqlServerConnection")));
}
else
{
    builder.Services.AddDbContext<ApplicationDbContext, PostgresDbContext>(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("PostgresConnection")));
}

// ---------------------------------------------------------------------------
// Identity (core only - no cookies, no Razor UI) + JWT bearer authentication
// AddIdentityCore instead of AddIdentity: AddIdentity registers cookie auth, which answers
// 401s with a 302 redirect to a login page and breaks an API.
// ---------------------------------------------------------------------------
builder.Services.AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireNonAlphanumeric = false;
        options.Password.RequiredLength = 6;

        options.User.RequireUniqueEmail = true;

        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
        options.Lockout.MaxFailedAccessAttempts = 5;
    })
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey) || jwtKey.Length < 32)
{
    throw new InvalidOperationException(
        "Jwt:Key is missing or shorter than 32 characters. " +
        "Set it with user-secrets (dotnet user-secrets set \"Jwt:Key\" \"<random 32+ chars>\") or the Jwt__Key environment variable.");
}

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidateAudience = true,
            ValidAudience = builder.Configuration["Jwt:Audience"],
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// ---------------------------------------------------------------------------
// CORS (React dev server / production site)
// ---------------------------------------------------------------------------
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
    options.AddPolicy("react", policy => policy
        .WithOrigins(corsOrigins)
        .AllowAnyHeader()   // Authorization, Content-Type, X-Cart-Id
        .AllowAnyMethod()));

// ---------------------------------------------------------------------------
// Rate limiting (brute-force / spam protection on anonymous endpoints)
// ---------------------------------------------------------------------------
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 20,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        }));

    options.AddPolicy("contact", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0
        }));
});

// ---------------------------------------------------------------------------
// Caching
//   Redis (if configured) = shared second layer of HybridCache
//   HybridCache           = DATA cache  (in-memory first, Redis second)
//   Output cache          = HTTP RESPONSE cache for the public catalog GETs (in memory, tags, 60 s)
// ---------------------------------------------------------------------------
var redisConnection = builder.Configuration.GetConnectionString("Redis");
if (!string.IsNullOrWhiteSpace(redisConnection))
{
    // Register Redis BEFORE AddHybridCache: HybridCache uses it automatically as its second layer.
    builder.Services.AddStackExchangeRedisCache(options =>
    {
        options.Configuration = redisConnection;
        options.InstanceName = "ecommerce:";   // prefix added to every key in Redis
    });
}

builder.Services.AddHybridCache(options =>
{
    options.DefaultEntryOptions = new HybridCacheEntryOptions
    {
        Expiration = TimeSpan.FromMinutes(5),           // lifetime in Redis
        LocalCacheExpiration = TimeSpan.FromMinutes(1)  // lifetime in this app's memory
    };
});

builder.Services.AddOutputCache(options =>
{
    options.AddPolicy(CacheKeys.CatalogPolicy, policy => policy
            .AddPolicy<PublicCatalogCachePolicy>()
            .Expire(TimeSpan.FromSeconds(60))
            // only the query keys the endpoints really use, so random ?x=123 can't flood the cache
            .SetVaryByQuery("searchTerm", "categoryId", "minPrice", "maxPrice", "sortBy", "pageNumber", "pageSize")
            // CORS headers are part of the cached response: keep one entry per calling origin
            .SetVaryByHeader("Origin")
            .Tag(CacheKeys.CatalogTag),
        excludeDefaultPolicy: true);
});

// ---------------------------------------------------------------------------
// Hangfire
// ---------------------------------------------------------------------------
builder.Services.AddHangfire(config =>
{
    config
        .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
        .UseSimpleAssemblyNameTypeSerializer()
        .UseRecommendedSerializerSettings();

    if (builder.Environment.IsDevelopment())
    {
        config.UseSqlServerStorage(builder.Configuration.GetConnectionString("SqlServerConnection"));
    }
    else
    {
        config.UseInMemoryStorage();   // jobs are lost on restart;
    }
});
builder.Services.AddHangfireServer();  
builder.Services.AddScoped<EmailJobs>();
builder.Services.AddScoped<CartCleanupJobs>();
builder.Services.AddScoped<OrderJobs>();
builder.Services.AddScoped<InventoryJobs>();

// ---------------------------------------------------------------------------
// Application services (repositories / services unchanged in structure)
// ---------------------------------------------------------------------------
builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
builder.Services.AddScoped<IProductRepository, ProductRepository>();
builder.Services.AddScoped<ICartRepository, CartRepository>();
builder.Services.AddScoped<IOrderRepository, OrderRepository>();
builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

builder.Services.AddScoped<IProductService, ProductService>();
builder.Services.AddScoped<ICategoryService, CategoryService>();
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddScoped<IOrderService, OrderService>();
builder.Services.AddScoped<IDashboardService, DashboardService>();
builder.Services.AddScoped<IImageStorageService, LocalImageStorageService>();
builder.Services.AddScoped<TokenService>();
builder.Services.AddSingleton<CatalogCache>();

builder.Services.Configure<SmtpSettings>(builder.Configuration.GetSection("Smtp"));
builder.Services.AddTransient<IEmailService, EmailSender>();

builder.Services.AddHttpContextAccessor(); // CartService reads the user / X-Cart-Id header

builder.Services.AddHealthChecks();

// ---------------------------------------------------------------------------
// API plumbing
// ---------------------------------------------------------------------------
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "EcommerceStore API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Paste the JWT returned by /api/auth/login"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
    c.OperationFilter<CartIdHeaderOperationFilter>();
});

var app = builder.Build();

app.Logger.LogInformation("Cache provider: {Provider}",
    string.IsNullOrWhiteSpace(redisConnection) ? "in-memory (Redis NOT configured)" : "Redis");

// ---------------------------------------------------------------------------
// Migrate + seed (unchanged)
// ---------------------------------------------------------------------------
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<ApplicationDbContext>();
        await context.Database.MigrateAsync();

        var userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        await DbInitializer.SeedAsync(context, userManager, roleManager);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while seeding the database.");
    }
}

try
{
    var recurringJobs = app.Services.GetRequiredService<IRecurringJobManager>();

    recurringJobs.AddOrUpdate<CartCleanupJobs>(
        "cleanup-guest-carts",
        job => job.DeleteAbandonedGuestCartsAsync(),
        Cron.Daily(3),                                   // every day at 03:00 UTC
        new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Could not register the recurring jobs.");
}


// ---------------------------------------------------------------------------
// HTTP pipeline
// ---------------------------------------------------------------------------
app.UseExceptionHandler();   // -> GlobalExceptionHandler (JSON problem details)

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
else
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseStaticFiles();        // serves wwwroot/images/products and wwwroot/uploads/products

app.UseRouting();

app.UseCors("react");

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.UseOutputCache();

if (app.Environment.IsDevelopment())
{
    app.UseHangfireDashboard("/hangfire", new DashboardOptions
    {
        Authorization = new[] { new OpenDashboardAuthorizationFilter() }
    });
}

app.MapControllers();

app.MapHealthChecks("/health");

app.Run();
