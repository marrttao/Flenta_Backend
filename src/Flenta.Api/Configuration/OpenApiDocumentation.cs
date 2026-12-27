using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Flenta.Api.Configuration;

/// <summary>Documents what every endpoint shares: bearer sessions, error codes and the one-time code step.</summary>
internal static class OpenApiDocumentation
{
    private const string Scheme = "Bearer";

    public static OpenApiOptions AddFlentaDocumentation(this OpenApiOptions options)
    {
        options.AddDocumentTransformer((document, _, _) =>
        {
            document.Info.Title = "Flenta API";
            document.Info.Description = "Sandbox banking API. Errors use application/problem+json with a stable \"code\" field.";
            document.Components ??= new OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes[Scheme] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                Description = "Access token from /api/auth/login, /api/auth/refresh or another sign-in endpoint."
            };
            return Task.CompletedTask;
        });
        options.AddOperationTransformer(Describe);
        return options;
    }

    private static Task Describe(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken ct)
    {
        if (context.Description.ActionDescriptor is not ControllerActionDescriptor action) return Task.CompletedTask;
        var metadata = action.EndpointMetadata;
        var parameters = context.Description.ParameterDescriptions;

        if (parameters.Count > 0) Add("400", "The request is invalid.");
        if (!metadata.OfType<IAllowAnonymous>().Any())
        {
            Add("401", "The session is missing, invalid or ended.");
            Add("403", "Access is denied: verification, a second factor or a role is required.");
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement { [new OpenApiSecuritySchemeReference(Scheme, context.Document)] = [] });
        }
        if (parameters.Any(p => p.Source.Id == "Path")) Add("404", "The resource does not exist or belongs to someone else.");
        if (!HttpMethods.IsGet(context.Description.HttpMethod ?? "")) Add("409", "The request conflicts with the current state.");
        if (action.MethodInfo.IsDefined(typeof(FinancialOtpAttribute), false))
            Add("428", "Repeat the same request with the X-Otp-Id and X-Otp-Code headers from this challenge.");
        if (metadata.OfType<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>().Any())
            Add("429", "Too many attempts. Retry after the Retry-After interval.");
        Add("503", "A required service is unavailable.");
        return Task.CompletedTask;

        void Add(string status, string description)
        {
            operation.Responses ??= [];
            operation.Responses.TryAdd(status, new OpenApiResponse { Description = description });
        }
    }
}
