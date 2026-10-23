using Asp.Versioning.ApiExplorer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ChurchManagement.Api.Extensions;

public static class SwaggerExtensions
{
    public static IServiceCollection AddSwaggerDocs(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Paste the access token only (no 'Bearer ' prefix)."
            });
            o.OperationFilter<BearerAuthOperationFilter>();

            var xml = Path.Combine(AppContext.BaseDirectory, $"{typeof(Program).Assembly.GetName().Name}.xml");
            if (File.Exists(xml)) o.IncludeXmlComments(xml);
        });
        services.ConfigureOptions<ConfigureSwaggerOptions>();
        return services;
    }

    // Only on in Development, or when Swagger:Enabled is true
    public static WebApplication UseSwaggerDocs(this WebApplication app)
    {
        if (!app.Environment.IsDevelopment() && !app.Configuration.GetValue<bool>("Swagger:Enabled"))
            return app;

        app.UseSwagger();
        app.UseSwaggerUI(o =>
        {
            var provider = app.Services.GetRequiredService<IApiVersionDescriptionProvider>();
            foreach (var d in provider.ApiVersionDescriptions)
                o.SwaggerEndpoint($"/swagger/{d.GroupName}/swagger.json", $"Church Management API {d.GroupName.ToUpperInvariant()}");
            o.EnablePersistAuthorization();
        });
        return app;
    }
}

// One swagger document per API version
public class ConfigureSwaggerOptions(IApiVersionDescriptionProvider provider) : IConfigureOptions<SwaggerGenOptions>
{
    public void Configure(SwaggerGenOptions options)
    {
        foreach (var description in provider.ApiVersionDescriptions)
        {
            options.SwaggerDoc(description.GroupName, new OpenApiInfo
            {
                Title = "Church Management API",
                Version = description.ApiVersion.ToString(),
                Description = "Members, ministries, services & attendance, and giving for a single church."
            });
        }
    }
}

// Padlock only on endpoints that need a token (everything except [AllowAnonymous], because of the fallback policy)
public class BearerAuthOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var metadata = context.ApiDescription.ActionDescriptor.EndpointMetadata;
        if (metadata.OfType<IAllowAnonymous>().Any()) return;

        operation.Security = new List<OpenApiSecurityRequirement>
        {
            new()
            {
                [new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
                }] = Array.Empty<string>()
            }
        };

        operation.Responses.TryAdd("401", new OpenApiResponse { Description = "Missing or invalid token" });
        operation.Responses.TryAdd("403", new OpenApiResponse { Description = "Authenticated but not allowed" });
    }
}
