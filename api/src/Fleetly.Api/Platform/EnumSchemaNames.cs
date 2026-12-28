using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Fleetly.Api.Platform;

/// <summary>Marks every property of a response as present, so that the generated TypeScript types are exact.</summary>
internal sealed class EnumSchemaNames : IOpenApiSchemaTransformer
{
    public Task TransformAsync(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        if (schema.Properties is { Count: > 0 } properties && context.JsonPropertyInfo is null)
        {
            schema.Required = new HashSet<string>(properties.Keys);
        }

        return Task.CompletedTask;
    }
}
