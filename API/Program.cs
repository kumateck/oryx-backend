using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using API.Config.Swagger;
using API.Database.Seeds;
using APP;
using APP.Mapper;
using APP.Middlewares;
using APP.Services.ErrorLogging;
using Asp.Versioning;
using AutoMapper.Internal;
using DOMAIN.Entities.Roles;
using DOMAIN.Entities.Users;
using INFRASTRUCTURE.Context;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

// Run inside the deployed API container with its environment/network/secret mounts.
// No HTTP listener, database, migrations, seeding or telemetry is started by this probe.
if (args.Length == 1 && args[0] == "--formula-readiness")
{
    Environment.ExitCode = await API.Operations.FormulaReadinessCommand.RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);

// Production error visibility:
//  1. Every Error/Critical log is stored in this instance's own database (ErrorLogs table) with the
//     request details, readable by IT users at GET /api/v1/error-log. Works on customer servers
//     without any outside service. Settings: "ErrorLogging" section (env ErrorLogging__*).
//  2. When ErrorLogging:CollectorUrl and CollectorApiKey are set, stored errors are also sent over
//     HTTPS to the central Oryx Monitor (re-sent after outages), plus a heartbeat every few minutes.
//  3. Console output carries UTC timestamps and the request's TraceId, for `docker logs`.
//  4. Sentry, when enabled, gets the same errors tagged with this customer instance and release.
builder.Services.AddErrorLogging(builder.Configuration);
builder.Logging.AddSimpleConsole(o =>
{
    o.IncludeScopes = true;
    o.UseUtcTimestamp = true;
    o.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ ";
});

builder.Services.Configure<APP.Services.FinanceLedger.FinanceLedgerOptions>(
    builder.Configuration.GetSection(APP.Services.FinanceLedger.FinanceLedgerOptions.Section));
builder.Services.AddScoped<API.Controllers.FinanceLedgerSwitchFilter>();

var errorLogOptions = builder.Configuration.GetSection(ErrorLogOptions.Section).Get<ErrorLogOptions>() ?? new ErrorLogOptions();
const string defaultSentryDsn =
    "https://a2211e70914a3e5d12bfc5840da8fc2f@o4507771832762368.ingest.de.sentry.io/4507771836301392";

if (!args.Contains("--export-openapi") && builder.Configuration.GetValue("Sentry:Enabled", true))
    builder.WebHost.UseSentry(o =>
    {
        var dsn = builder.Configuration["Sentry:Dsn"];
        o.Dsn = string.IsNullOrWhiteSpace(dsn) ? defaultSentryDsn : dsn;
        o.Debug = false;
        // Separates customers in Sentry and ties each error to the deployed build.
        o.Environment = errorLogOptions.ResolveInstance();
        o.Release = errorLogOptions.ResolveRelease();
        // Customer data (request bodies, user details) stays in the instance's own error log.
        o.SendDefaultPii = false;
        o.MaxRequestBodySize = Sentry.Extensibility.RequestSize.None;
        o.TracesSampleRate = builder.Configuration.GetValue("Sentry:TracesSampleRate", 0.2);
    });

// Add services to the container.
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.EnableAnnotations();
    options.DescribeAllParametersInCamelCase();
    // QC and legacy OOS endpoints intentionally use similarly named request
    // DTOs. Use fully-qualified names so Swagger can expose both contracts.
    options.CustomSchemaIds(type => type.FullName);

    options.AddSecurityDefinition(
        "Bearer",
        new OpenApiSecurityScheme
        {
            Description =
                "JWT Authorization Header using Bearer Security Scheme. \r\r\r\r Enter Bearer [space] and then the security token to authenticate",
            Name = "Authorization",
            In = ParameterLocation.Header,
            Type = SecuritySchemeType.ApiKey,
            Scheme = "Bearer",
        }
    );

    options.AddSecurityRequirement(
        new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = "Bearer",
                    },
                    Scheme = "oauth2",
                    Name = "Bearer",
                    In = ParameterLocation.Header,
                },
                []
            },
        }
    );
    options.OperationFilter<ReApplyOptionalParameterFilter>();
    options.OperationFilter<SwaggerHeaderFilter>();
    options.OperationFilter<ReportHistoryParameterFilter>();
    options.SchemaFilter<SwitchDepartmentRequestSchemaFilter>();

    var xmlFile = $"{Assembly.GetExecutingAssembly().GetName().Name}.xml";
    var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
    options.IncludeXmlComments(xmlPath);
});

//add memory caching
builder.Services.AddMemoryCache();

//Add Cors
builder.Services.AddCors(options =>
{
    options.AddPolicy(
        "default",
        policyBuilder =>
        {
            policyBuilder
                .AllowAnyOrigin()
                .AllowAnyHeader()
                .AllowAnyMethod()
                // Lets the web/desktop client read the error reference to show users.
                .WithExposedHeaders(ExceptionHandlingMiddleware.TraceIdHeader);
        }
    );
});

//validate model state
builder
    .Services.AddControllers(options =>
    {
        // Department scope runs first, outside any historical snapshot the history filter opens.
        options.Filters.Add<API.Filters.ReportDepartmentScopeFilter>();
        options.Filters.Add<API.Filters.ReportHistoryFilter>();
        // Dates in query strings and routes are read as UTC, like those in request bodies.
        options.ModelBinderProviders.Insert(0, new API.Dates.UtcDateTimeModelBinderProvider());
    })
    .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new API.Dates.UtcDateTimeJsonConverter()))
    .ConfigureApiBehaviorOptions(options =>
    {
        options.InvalidModelStateResponseFactory = context =>
        {
            var errors = context
                .ModelState.Where(x => x.Value.Errors.Count > 0)
                .Select(x => new
                {
                    Code = x.Key,
                    Description = x.Value.Errors.Select(e => e.ErrorMessage).FirstOrDefault(),
                })
                .ToArray();

            var problemDetails = new ProblemDetails
            {
                Type = "https://datatracker.ietf.org/doc/html/rfc7231#section-6.5.1",
                Title = "One or more validation errors occurred.",
                Status = StatusCodes.Status422UnprocessableEntity,
                Extensions = { ["errors"] = errors },
            };

            return new ObjectResult(problemDetails)
            {
                StatusCode = StatusCodes.Status422UnprocessableEntity,
            };
        };
    });

//add http context accessor
builder.Services.AddHttpContextAccessor();

// Configure rate limiting
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter(
        "fixed",
        opt =>
        {
            opt.PermitLimit = 10;
            opt.Window = TimeSpan.FromMinutes(1);
            opt.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
            opt.QueueLimit = 2;
        }
    );
});

//add automapper
builder.Services.AddAutoMapper(
    cfg =>
    {
        cfg.Internal().MaxExecutionPlanDepth = 32;
        cfg.Internal().ForAllMaps((_, map) => map.MaxDepth(32));
    },
    typeof(OryxMapper)
);

//configure database
var defaultDbConnectionString =
    Environment.GetEnvironmentVariable("connectionString")
    ?? builder.Configuration.GetConnectionString("DefaultConnection");

builder.Services.AddDbContext<ApplicationDbContext>(o => o.UseNpgsql(defaultDbConnectionString));

// Build brief 11: Data Protection's key ring must be persisted to the database, not the
// default local-filesystem key ring — otherwise an AI provider key encrypted on one
// instance is undecryptable after a restart or on any other instance behind a load balancer.
builder.Services.AddDataProtection().PersistKeysToDbContext<ApplicationDbContext>();

// Refuse to persist a price without the unit it was quoted in. On unless explicitly set to
// false: it only judges writes of a price or its unit, so legacy rows do not trip it.
ApplicationDbContext.EnforcePriceUoM = builder.Configuration.GetValue(
    "Procurement:EnforcePriceUoM",
    true
);

// Saves of daily work look for a connected company only while the finance ledger is on.
ApplicationDbContext.KeepsFinanceDailyFacts = builder.Configuration.GetValue("FinanceLedger:Enabled", false);

builder
    .Services.AddIdentityCore<User>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequiredLength = 8;
        options.Password.RequireNonAlphanumeric = true;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = false;
    })
    .AddRoles<Role>()
    .AddUserManager<UserManager<User>>()
    .AddEntityFrameworkStores<ApplicationDbContext>()
    .AddDefaultTokenProviders();

//add authentication
var jwtKey = builder.Configuration["JwtSettings:Key"];
var keyBytes = Encoding.ASCII.GetBytes(jwtKey ?? string.Empty);

TokenValidationParameters tokenValidation = new()
{
    IssuerSigningKey = new SymmetricSecurityKey(keyBytes),
    ValidateLifetime = true,
    ValidateAudience = false,
    ValidateIssuer = false,
    ClockSkew = TimeSpan.Zero,
    NameClaimType = ClaimTypes.NameIdentifier,
    RoleClaimType = ClaimTypes.Role,
};

builder.Services.AddSingleton(tokenValidation);

builder
    .Services.AddAuthentication(authOptions =>
    {
        authOptions.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        authOptions.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(jwtOptions =>
    {
        jwtOptions.TokenValidationParameters = tokenValidation;
        // Tokens live for months, so a blocked or deleted account is refused on every request, not only at sign-in.
        jwtOptions.Events = new JwtBearerEvents { OnTokenValidated = API.Authorization.ActiveAccount.Require };
    });

builder.Services.AddAuthorization();

builder.Services.AddTransientServices();
builder.Services.AddScopedServices();
builder.Services.AddSingletonServices();
builder.Services.AddInfrastructure();

//add api versioning
builder
    .Services.AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1);
        options.ApiVersionReader = new UrlSegmentApiVersionReader();
    })
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'V";
        options.SubstituteApiVersionInUrl = true;
    });

builder.Services.ConfigureOptions<ConfigureSwaggerGenOptions>();

var app = builder.Build();

if (API.Config.Swagger.ContractExport.TryExport(app, args)) return;

app.SeedData();

// // Database changes are a controlled deployment step. Keeping this opt-in prevents
// // application startup and EF design-time commands from mutating a production database.
// if (builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
// {
//
// }

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment()) { }

// Configure the HTTP request pipeline.
app.UseHttpsRedirection();

app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.DisplayRequestDuration();

    var descriptions = app.DescribeApiVersions();
    foreach (var description in descriptions)
    {
        var url = $"/swagger/{description.GroupName}/swagger.json";
        var name = description.GroupName.ToUpperInvariant();

        options.SwaggerEndpoint(url, name);
    }
    options.RoutePrefix = "";
    options.DefaultModelsExpandDepth(-1);
    options.EnableDeepLinking();
});

app.UseMiddleware<SentryPerformanceMiddleware>();

app.UseMiddleware<ExceptionHandlingMiddleware>();

app.UseMiddleware<ActivityLogMiddleware>();

app.UseMiddleware<HolidayBlockingMiddleware>();

app.UseRouting();

// CORS must run before authentication and authorization so browser preflight
// requests are answered without being challenged by the fallback auth policy.
app.UseCors("default");

app.UseAuthentication();

app.UseAuthorization();

app.UseStaticFiles();

app.MapControllers();

app.Run();
