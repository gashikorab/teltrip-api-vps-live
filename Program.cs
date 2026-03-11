using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Data;
using System.Text;
using teltripAPI;
using teltripAPI.Repository.POS;
using teltripAPI.Services;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

/* ===============================
   CONFIGURATION (FIXED)
   =============================== */
builder.Configuration
    .AddJsonFile("appsettings.json", optional: false)
    .AddJsonFile($"appsettings.{builder.Environment.EnvironmentName}.json", optional: true)
    .AddEnvironmentVariables();

/* ===============================
   SERVICES
   =============================== */
builder.Services.AddControllers();

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "Teltrip API",
        Version = "v1"
    });
});

// Mail
builder.Services.Configure<TeltripSmtpSettings>(builder.Configuration.GetSection("TeltripSmtpSettings"));
builder.Services.Configure<GenerikSmtpSettings>(builder.Configuration.GetSection("GenerikSmtpSettings"));
builder.Services.Configure<B2BSmtpSettings>(builder.Configuration.GetSection("B2BSmtpSettings"));
builder.Services.Configure<GenericEmailSettings>(builder.Configuration.GetSection("GenericEmail"));
builder.Services.AddTransient<IMailService, MailService>();
builder.Services.AddTransient<IGenericEmailService, GenericEmailService>();

builder.Services.AddScoped<EsimService>();
builder.Services.AddScoped<ShopifyService>();
builder.Services.AddScoped<NotificationRepository>();

/* ===============================
   APP CONFIG VALUES
   =============================== */
AppConfigurations.ShopifyShop = builder.Configuration["ShopifyShop"] ?? "";
AppConfigurations.ShopfiyToken = builder.Configuration["ShopfiyToken"] ?? "";
AppConfigurations.APIVersion = builder.Configuration["APIVersion"] ?? "";
AppConfigurations.ESIMVaultAPI = builder.Configuration["ESIMVaultAPI"] ?? "";
AppConfigurations.PostgresDbConnectionString =
    builder.Configuration["PostgresDbConnectionString"] ?? "";

/* ===============================
   SERILOG
   =============================== */
builder.Host.UseSerilog((context, configuration) =>
    configuration.ReadFrom.Configuration(context.Configuration));

/* ===============================
   CORS (FIXED – NO OLD IPs)
   =============================== */
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        policy
            .WithOrigins(
                "https://pos.teltripesim.com",
                "https://partner.teltrip.com",
                "http://localhost:3000"
            )
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

/* ===============================
   JWT AUTH (FIXED – HARD FAIL)
   =============================== */
var jwtKey = builder.Configuration["Jwt:Key"];
if (string.IsNullOrWhiteSpace(jwtKey))
{
    throw new Exception("JWT Key is missing. Check appsettings.Reseller.json");
}

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidAudience = builder.Configuration["Jwt:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(jwtKey)
        )
    };
});

/* ===============================
   DATABASE
   =============================== */
builder.Services.AddScoped<IDbConnection>(sp =>
{
    var conn = new Npgsql.NpgsqlConnection(
        AppConfigurations.PostgresDbConnectionString
    );
    conn.Open();
    return conn;
});

/* ===============================
   DI
   =============================== */
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<POSPackageRepository>();
builder.Services.AddScoped<ResellerRepository>();

/* ===============================
   PIPELINE
   =============================== */
var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseSerilogRequestLogging();

if (!app.Environment.IsEnvironment("Reseller"))
{
    app.UseHttpsRedirection();
}


app.UseRouting();

app.UseCors("AllowFrontend");

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => Results.Ok("Teltrip API is running"));
app.MapControllers();

app.Run();
