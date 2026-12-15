using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using FluentValidation;
using Rpms.Api;
using Rpms.Api.Authorization;
using Rpms.Api.ErrorHandling;
using Rpms.Api.OpenApi;
using Rpms.Application.Auth;
using Rpms.Infrastructure;
using Rpms.Infrastructure.Identity;
using Rpms.Infrastructure.Seed;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("Rpms")
    ?? throw new InvalidOperationException(
        "Connection string 'Rpms' is not configured. Set it with: dotnet user-secrets set \"ConnectionStrings:Rpms\" \"<connection string>\" --project src/Rpms.Api");

var jwtSection = builder.Configuration.GetSection(JwtOptions.SectionName);
var jwt = jwtSection.Get<JwtOptions>() ?? new JwtOptions();
if (string.IsNullOrWhiteSpace(jwt.SigningKey))
{
    throw new InvalidOperationException(
        "Jwt:SigningKey is not configured. Set a random key of at least 32 characters with: dotnet user-secrets set \"Jwt:SigningKey\" \"<key>\" --project src/Rpms.Api");
}

builder.Services.AddInfrastructure(connectionString);
builder.Services.AddRpmsIdentity(options => jwtSection.Bind(options));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = JwtTokenService.CreateSigningKey(jwt.SigningKey),
            NameClaimType = RpmsClaims.Email,
            RoleClaimType = RpmsClaims.Role,
            ClockSkew = TimeSpan.FromMinutes(1),
        };
    });
builder.Services.AddAuthorization(options => options.AddRpmsPolicies());
builder.Services.AddValidatorsFromAssemblyContaining<LoginRequestValidator>();

builder.Services
    .AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper)));
builder.Services.AddRpmsErrorHandling();
builder.Services.AddRpmsApplicationServices();
builder.Services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

await app.Services.InitialiseDatabaseAsync(app.Configuration);
await app.Services.SeedDemoDataAsync(app.Configuration);

// SRS 4.2: Swagger UI stays on in every environment (including Azure) for marking.
app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "RPMS API v1");
    options.RoutePrefix = "swagger";
});

app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

await app.RunAsync();
