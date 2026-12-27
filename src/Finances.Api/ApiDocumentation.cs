using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Finances.Api;

internal static class ApiDocumentation
{
    public static IServiceCollection AddApiDocumentation(this IServiceCollection services) => services.AddOpenApi(options =>
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info = new OpenApiInfo { Title = "Finances", Version = "v1" };
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[SessionAuthentication.SchemeName] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                Description = "The token returned by POST /sessions.",
            };
            return Task.CompletedTask;
        });

        // Data validated by hand does not declare its type, and amounts would be shown as floating point.
        options.AddSchemaTransformer((schema, context, _) =>
        {
            if (context.JsonPropertyInfo?.CustomConverter is LenientString)
            {
                schema.Type = JsonSchemaType.String;
            }
            else if (context.JsonTypeInfo.Type == typeof(decimal))
            {
                schema.Type = JsonSchemaType.Number;
                schema.Format = "decimal";
                schema.Pattern = null;
            }
            else if (context.JsonTypeInfo.Type == typeof(TransactionInput) && schema.Properties is { } properties)
            {
                properties["amount"] = new OpenApiSchema
                {
                    Type = JsonSchemaType.Number,
                    Format = "decimal",
                    Description = "Negative if the money goes out, positive if it comes in. Up to two decimals.",
                };
            }

            return Task.CompletedTask;
        });

        options.AddOperationTransformer((operation, context, _) =>
        {
            if (!context.Description.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
            {
                operation.Security =
                [
                    new OpenApiSecurityRequirement
                    {
                        [new OpenApiSecuritySchemeReference(SessionAuthentication.SchemeName, context.Document)] = [],
                    },
                ];
            }

            return Task.CompletedTask;
        });
    });
}
