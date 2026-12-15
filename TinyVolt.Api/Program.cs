using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using TinyVolt.Api;
using TinyVolt.Api.Middleware;
using TinyVolt.Business;
using TinyVolt.Business.Services;
using TinyVolt.DataAccess;

var builder = WebApplication.CreateBuilder(args);

var jwtSettings = builder.Configuration.GetSection("Jwt").Get<JwtSettings>()
    ?? throw new InvalidOperationException("The Jwt section is missing from appsettings.");

if (jwtSettings.Key.Length < 32)
{
    throw new InvalidOperationException("Jwt:Key must be at least 32 characters.");
}

builder.Services.AddDbContext<TinyVoltContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("TinyVolt")));

var googleSettings = builder.Configuration.GetSection("Google").Get<GoogleSettings>() ?? new GoogleSettings();
var paypalSettings = builder.Configuration.GetSection("PayPal").Get<PayPalSettings>() ?? new PayPalSettings();
var tuwaiqSettings = builder.Configuration.GetSection("TuwaiqPay").Get<TuwaiqPaySettings>() ?? new TuwaiqPaySettings();
var emailSettings = builder.Configuration.GetSection("Email").Get<EmailSettings>() ?? new EmailSettings();
var tiktokSettings = builder.Configuration.GetSection("TikTok").Get<TikTokSettings>() ?? new TikTokSettings();
var snapSettings = builder.Configuration.GetSection("Snap").Get<SnapSettings>() ?? new SnapSettings();
var mapitSettings = builder.Configuration.GetSection("Mapit").Get<MapitSettings>() ?? new MapitSettings();

builder.Services.AddSingleton(jwtSettings);
builder.Services.AddSingleton(googleSettings);
builder.Services.AddSingleton(paypalSettings);
builder.Services.AddSingleton(tuwaiqSettings);
builder.Services.AddSingleton(emailSettings);
builder.Services.AddSingleton(tiktokSettings);
builder.Services.AddSingleton(snapSettings);
builder.Services.AddSingleton(mapitSettings);
builder.Services.AddSingleton<JwtTokenGenerator>();
builder.Services.AddSingleton<OrderLinks>();
builder.Services.AddHttpClient();
builder.Services.AddScoped<MailService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<ProductService>();
builder.Services.AddScoped<OrderService>();
builder.Services.AddScoped<PayPalService>();
builder.Services.AddScoped<TuwaiqPayService>();
builder.Services.AddScoped<MapitService>();
builder.Services.AddScoped<ReturnService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<TikTokEventsService>();
builder.Services.AddScoped<SnapEventsService>();
builder.Services.AddScoped<StorefrontService>();
builder.Services.AddScoped<ReviewService>();

var limits = builder.Configuration.GetSection("RateLimiting").Get<RateLimitSettings>() ?? new RateLimitSettings();
var window = TimeSpan.FromSeconds(Math.Max(1, limits.WindowSeconds));

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        var http = context.HttpContext;

        if (http.Response.HasStarted)
        {
            return;
        }

        var env = http.RequestServices.GetRequiredService<IWebHostEnvironment>();
        var log = http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("RateLimit");
        var line = "RATE " + http.Request.Method + " " + http.Request.Path + " ip=" + ClientIp.Of(http);
        log.LogWarning("{Line}", line);
        ApiLog.Write(env, line);
        http.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        http.Response.ContentType = "application/json";
        await http.Response.WriteAsync("{\"message\":\"Too many requests. Wait a minute and try again.\"}", token);
    };

    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(http =>
    {
        if (!http.Request.Path.StartsWithSegments("/api"))
        {
            return RateLimitPartition.GetNoLimiter("static");
        }

        return RateLimitPartition.GetFixedWindowLimiter(ClientIp.Of(http), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = Math.Max(1, limits.PermitLimit),
            Window = window,
            QueueLimit = 0
        });
    });

    options.AddPolicy("auth", http => Fixed(http, Math.Max(1, limits.AuthPermitLimit)));
    options.AddPolicy("pay", http => Fixed(http, Math.Max(1, limits.PayPermitLimit)));
    options.AddPolicy("returns", http => Fixed(http, Math.Max(1, limits.ReturnPermitLimit)));
    options.AddPolicy("activity", http => Fixed(http, Math.Max(1, limits.ActivityPermitLimit)));
    options.AddPolicy("admin", http => Fixed(http, Math.Max(1, limits.AdminPermitLimit)));

    RateLimitPartition<string> Fixed(HttpContext http, int permit)
    {
        return RateLimitPartition.GetFixedWindowLimiter(ClientIp.Of(http), _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permit,
            Window = window,
            QueueLimit = 0
        });
    }
});

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = true;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSettings.Key))
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddControllers();

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownNetworks.Clear();
    options.KnownProxies.Clear();
});

var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? Array.Empty<string>();
builder.Services.AddCors(options =>
{
    options.AddPolicy("web", policy =>
    {
        policy.WithOrigins(origins)
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Paste the token from /api/auth/login."
    });

    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<TinyVoltContext>();
    var connection = db.Database.GetDbConnection();
    await connection.OpenAsync();
    await using var command = connection.CreateCommand();
    command.CommandText = "SELECT COL_LENGTH(N'dbo.Variants', N'Stock')";
    var column = await command.ExecuteScalarAsync();

    if (column is null or DBNull)
    {
        command.CommandText = "ALTER TABLE dbo.Variants ADD Stock int NOT NULL CONSTRAINT DF_Variants_Stock DEFAULT 0";
        await command.ExecuteNonQueryAsync();
        command.CommandText = "UPDATE dbo.Variants SET Stock = 1 WHERE Color = N'Black' AND Capacity IN (N'2000 mAh', N'4000 mAh')";
        await command.ExecuteNonQueryAsync();
    }

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Variants_Stock')
            ALTER TABLE dbo.Variants ADD CONSTRAINT CK_Variants_Stock CHECK (Stock >= 0)
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF OBJECT_ID(N'dbo.PasswordResets', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.PasswordResets (
                ResetID int IDENTITY(1,1) NOT NULL CONSTRAINT PK_PasswordResets PRIMARY KEY,
                UserID int NOT NULL,
                TokenHash char(64) NOT NULL,
                ExpiresAt datetime NOT NULL,
                UsedAt datetime NULL,
                CreatedAt datetime NOT NULL,
                CONSTRAINT FK_PasswordResets_Users FOREIGN KEY (UserID) REFERENCES dbo.Users(UserID)
            );
        END
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = N'UX_PasswordResets_TokenHash' AND object_id = OBJECT_ID(N'dbo.PasswordResets'))
            CREATE UNIQUE INDEX UX_PasswordResets_TokenHash ON dbo.PasswordResets(TokenHash)
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF COL_LENGTH(N'dbo.Orders', N'PaymentMethod') IS NULL
            ALTER TABLE dbo.Orders ADD PaymentMethod varchar(20) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'TampayOrderId') IS NULL
            ALTER TABLE dbo.Orders ADD TampayOrderId varchar(80) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'TampayStatus') IS NULL
            ALTER TABLE dbo.Orders ADD TampayStatus varchar(20) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'TuwaiqMerchantTxId') IS NULL
            ALTER TABLE dbo.Orders ADD TuwaiqMerchantTxId varchar(120) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'TuwaiqBillId') IS NULL
            ALTER TABLE dbo.Orders ADD TuwaiqBillId bigint NULL;
        IF COL_LENGTH(N'dbo.Orders', N'AdsPayload') IS NULL
            ALTER TABLE dbo.Orders ADD AdsPayload nvarchar(1200) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'DeliveredAt') IS NULL
            ALTER TABLE dbo.Orders ADD DeliveredAt datetime NULL;
        IF COL_LENGTH(N'dbo.Orders', N'CancelledAt') IS NULL
            ALTER TABLE dbo.Orders ADD CancelledAt datetime NULL;
        IF COL_LENGTH(N'dbo.Orders', N'RefundedAt') IS NULL
            ALTER TABLE dbo.Orders ADD RefundedAt datetime NULL;
        """;
    await command.ExecuteNonQueryAsync();

    // Indexes must run in a separate batch after ADD COLUMN (SQL Server compiles the whole batch first).
    command.CommandText = """
        IF NOT EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_Orders_TampayOrderId' AND object_id = OBJECT_ID(N'dbo.Orders')
        )
            CREATE UNIQUE INDEX IX_Orders_TampayOrderId ON dbo.Orders (TampayOrderId) WHERE TampayOrderId IS NOT NULL;
        IF COL_LENGTH(N'dbo.Orders', N'TuwaiqMerchantTxId') IS NOT NULL
           AND NOT EXISTS (
            SELECT 1 FROM sys.indexes
            WHERE name = N'IX_Orders_TuwaiqMerchantTxId' AND object_id = OBJECT_ID(N'dbo.Orders')
        )
            CREATE UNIQUE INDEX IX_Orders_TuwaiqMerchantTxId ON dbo.Orders (TuwaiqMerchantTxId) WHERE TuwaiqMerchantTxId IS NOT NULL;
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF EXISTS (
            SELECT 1 FROM sys.check_constraints
            WHERE name = N'CK_Orders_Status' AND definition NOT LIKE N'%Cancelled%'
        )
            ALTER TABLE dbo.Orders DROP CONSTRAINT CK_Orders_Status;
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Orders_Status')
            ALTER TABLE dbo.Orders ADD CONSTRAINT CK_Orders_Status CHECK (
                Status = 'Pending'
                OR Status = 'Placed'
                OR Status = 'Preparing'
                OR Status = 'Shipped'
                OR Status = 'Delivered'
                OR Status = 'Cancelled'
            );
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF EXISTS (
            SELECT 1 FROM sys.check_constraints
            WHERE name = N'CK_Variants_Color' AND definition NOT LIKE N'%Pink%'
        )
            ALTER TABLE dbo.Variants DROP CONSTRAINT CK_Variants_Color;
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Variants_Color')
            ALTER TABLE dbo.Variants ADD CONSTRAINT CK_Variants_Color CHECK (
                Color = 'Black' OR Color = 'White' OR Color = 'Pink'
            );
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF EXISTS (
            SELECT 1 FROM sys.check_constraints
            WHERE name = N'CK_Variants_Capacity' AND definition NOT LIKE N'%1500 Lightning%'
        )
            ALTER TABLE dbo.Variants DROP CONSTRAINT CK_Variants_Capacity;
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_Variants_Capacity')
            ALTER TABLE dbo.Variants ADD CONSTRAINT CK_Variants_Capacity CHECK (
                Capacity = '2000 mAh'
                OR Capacity = '4000 mAh'
                OR Capacity = '1500 Lightning'
                OR Capacity = '1500 USB-C'
            );
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF NOT EXISTS (SELECT 1 FROM dbo.Products WHERE Name = N'Mini Power Bank')
            INSERT INTO dbo.Products (Name, Description)
            VALUES (
                N'Mini Power Bank',
                N'A tiny 1500mAh emergency keychain charger with a built-in cable. Hang it on your keys or bag. Ready when your phone is low.'
            );

        DECLARE @MiniID int = (SELECT TOP (1) ProductID FROM dbo.Products WHERE Name = N'Mini Power Bank');

        IF @MiniID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @MiniID AND Color = N'Black' AND Capacity = N'1500 Lightning')
            INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP, Stock)
            VALUES (@MiniID, N'Black', N'1500 Lightning', 12.99, 9.99, 2);

        IF @MiniID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @MiniID AND Color = N'Black' AND Capacity = N'1500 USB-C')
            INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP, Stock)
            VALUES (@MiniID, N'Black', N'1500 USB-C', 12.99, 9.99, 2);

        IF @MiniID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @MiniID AND Color = N'Pink' AND Capacity = N'1500 Lightning')
            INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP, Stock)
            VALUES (@MiniID, N'Pink', N'1500 Lightning', 12.99, 9.99, 2);

        IF @MiniID IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Variants WHERE ProductID = @MiniID AND Color = N'Pink' AND Capacity = N'1500 USB-C')
            INSERT INTO dbo.Variants (ProductID, Color, Capacity, PriceUSD, PriceGBP, Stock)
            VALUES (@MiniID, N'Pink', N'1500 USB-C', 12.99, 9.99, 2);
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF OBJECT_ID(N'dbo.StoreSettings', N'U') IS NULL
            CREATE TABLE dbo.StoreSettings (
                SettingKey varchar(50) NOT NULL CONSTRAINT PK_StoreSettings PRIMARY KEY,
                SettingValue nvarchar(200) NOT NULL
            );
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'Storefront')
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'Storefront', N'main');
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'SoldCount')
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'SoldCount', N'1842');
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'DisplayRating')
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'DisplayRating', N'4.5');
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'DisplayReviewCount')
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'DisplayReviewCount', N'86');
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'MiniStock2x2c')
        BEGIN
            UPDATE dbo.Variants
            SET Stock = 2
            WHERE Capacity IN (N'1500 Lightning', N'1500 USB-C')
              AND Color IN (N'Black', N'Pink');
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'MiniStock2x2c', N'1');
        END
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'MiniStock2x2d')
        BEGIN
            UPDATE dbo.Variants
            SET Stock = 2
            WHERE Capacity IN (N'1500 Lightning', N'1500 USB-C')
              AND Color IN (N'Black', N'Pink');
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'MiniStock2x2d', N'1');
        END
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'MiniStock2x2e')
        BEGIN
            UPDATE dbo.Variants
            SET Stock = 2
            WHERE Capacity IN (N'1500 Lightning', N'1500 USB-C')
              AND Color IN (N'Black', N'Pink');
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'MiniStock2x2e', N'1');
        END
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'MiniStock7a')
        BEGIN
            UPDATE dbo.Variants
            SET Stock = 7
            WHERE Capacity IN (N'1500 Lightning', N'1500 USB-C')
              AND Color IN (N'Black', N'Pink');
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'MiniStock7a', N'1');
        END
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'AllStock7a')
        BEGIN
            UPDATE dbo.Variants SET Stock = 7;
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'AllStock7a', N'1');
        END
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'AllStock7b')
        BEGIN
            UPDATE dbo.Variants SET Stock = 7;
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'AllStock7b', N'1');
        END
        -- Dec 2026: 2000 mAh is one piece per color; 4000 mAh is the main stock.
        IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'Stock2000One')
        BEGIN
            UPDATE dbo.Variants SET Stock = 1 WHERE Capacity = N'2000 mAh' AND Color IN (N'Black', N'White');
            UPDATE dbo.Variants SET Stock = 100 WHERE Capacity = N'4000 mAh';
            INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'Stock2000One', N'1');
        END
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF OBJECT_ID(N'dbo.ProductReviews', N'U') IS NULL
        BEGIN
            CREATE TABLE dbo.ProductReviews (
                ReviewID int IDENTITY(1, 1) NOT NULL CONSTRAINT PK_ProductReviews PRIMARY KEY,
                UserID int NOT NULL,
                Storefront varchar(20) NOT NULL,
                Stars tinyint NOT NULL,
                Body nvarchar(400) NOT NULL,
                CreatedAt datetime NOT NULL CONSTRAINT DF_ProductReviews_CreatedAt DEFAULT (GETUTCDATE()),
                CONSTRAINT FK_ProductReviews_Users FOREIGN KEY (UserID) REFERENCES dbo.Users (UserID),
                CONSTRAINT CK_ProductReviews_Stars CHECK (Stars BETWEEN 1 AND 5),
                CONSTRAINT CK_ProductReviews_Storefront CHECK (Storefront IN ('main', 'mini')),
                CONSTRAINT UQ_ProductReviews_UserStorefront UNIQUE (UserID, Storefront)
            );
        END
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        IF COL_LENGTH(N'dbo.Orders', N'Phone') IS NULL
            ALTER TABLE dbo.Orders ADD Phone nvarchar(30) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'Region') IS NULL
            ALTER TABLE dbo.Orders ADD Region nvarchar(100) NULL;
        IF COL_LENGTH(N'dbo.Orders', N'ShippingAmount') IS NULL
            ALTER TABLE dbo.Orders ADD ShippingAmount decimal(10, 2) NOT NULL CONSTRAINT DF_Orders_ShippingAmount DEFAULT (0);
        """;
    await command.ExecuteNonQueryAsync();

    command.CommandText = """
        DECLARE @sql nvarchar(max) = N'';
        SELECT @sql = @sql + N'ALTER TABLE dbo.Orders DROP CONSTRAINT ' + QUOTENAME(name) + N';'
        FROM sys.check_constraints
        WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
          AND definition LIKE N'%Currency%'
          AND definition NOT LIKE N'%SAR%';
        IF @sql <> N''
            EXEC sp_executesql @sql;
        IF NOT EXISTS (
            SELECT 1 FROM sys.check_constraints
            WHERE parent_object_id = OBJECT_ID(N'dbo.Orders')
              AND definition LIKE N'%SAR%'
        )
            ALTER TABLE dbo.Orders ADD CONSTRAINT CK_Orders_Currency CHECK (Currency IN ('USD', 'GBP', 'SAR'));
        IF OBJECT_ID(N'dbo.trg_Orders_BumpSoldCount', N'TR') IS NOT NULL
            DROP TRIGGER dbo.trg_Orders_BumpSoldCount;
        """;
    await command.ExecuteNonQueryAsync();
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseForwardedHeaders();
app.UseMiddleware<ExceptionMiddleware>();
app.UseMiddleware<RequestLogMiddleware>();
app.UseCors("web");
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));
app.MapControllers();

// TEMP (Dec 2026): one-time look at Mapit after startup: warehouses, city names and
// prices from Yanbu, written to the log. Removed once the integration is built.
_ = Task.Run(async () =>
{
    await Task.Delay(TimeSpan.FromSeconds(5));
    using var scope = app.Services.CreateScope();
    var mapit = scope.ServiceProvider.GetRequiredService<MapitService>();
    var log = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("MapitProbe");

    if (!mapit.IsConfigured)
    {
        log.LogWarning("MAPITPROBE no api key");
        return;
    }

    var (warehouses, whError) = await mapit.GetWarehousesAsync();
    foreach (var w in warehouses?["docs"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
    {
        log.LogInformation("MAPITPROBE warehouse id={Id} name={Name} city={City}",
            w?["id"]?.ToString(), w?["name"]?.ToString(), w?["address"]?["city"]?.ToString() ?? w?["city"]?.ToString());
    }
    if (whError is not null) log.LogWarning("MAPITPROBE warehouse error {Error}", whError);

    async Task<string?> CityAsync(string search)
    {
        var (found, error) = await mapit.SearchCitiesAsync(search);
        var docs = found?["docs"]?.AsArray();
        var names = string.Join(" | ", (docs ?? new System.Text.Json.Nodes.JsonArray()).Select(c => $"{c?["name_en"]}/{c?["name_ar"]}"));
        log.LogInformation("MAPITPROBE city search={Search} -> {Names} {Error}", search, names, error);
        return docs?.FirstOrDefault()?["name_en"]?.ToString();
    }

    await CityAsync("ينبع");
    var origin = await CityAsync("Yanbu");
    var targets = new[] { "Riyadh", "Jeddah", "Dammam", "Abha", "Tabuk" };

    foreach (var target in targets)
    {
        var destination = await CityAsync(target);

        if (origin is null || destination is null)
        {
            continue;
        }

        var (prices, priceError) = await mapit.PricesAsync(origin, destination);
        foreach (var c in prices?["deliveryCompany"]?.AsArray() ?? new System.Text.Json.Nodes.JsonArray())
        {
            log.LogInformation(
                "MAPITPROBE price {From}->{To} | {Company} | {Option} | {Service} | price={Price} cod={Cod} return={Return} time={Time} tracking={Tracking} pickup={Pickup}",
                origin, destination, c?["deliveryCompanyName"]?.ToString(), c?["deliveryOptionName"]?.ToString(),
                c?["serviceType"]?.ToString(), c?["price"]?.ToString(), c?["codCharge"]?.ToString(),
                c?["returnFee"]?.ToString(), c?["avgDeliveryTime"]?.ToString(), c?["trackingType"]?.ToString(),
                c?["pickupDropoff"]?.ToString());
        }
        if (priceError is not null) log.LogWarning("MAPITPROBE price {To} error {Error}", destination, priceError);
    }

    log.LogInformation("MAPITPROBE done");
});

app.Run();
