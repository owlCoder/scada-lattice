using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using ScadaLattice.Domain.Audit;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ScadaLattice.Adapters.Rest.Events;

/// <summary>
/// Documents the filter formats of GET /api/v1/events, which the controller receives as text.
/// </summary>
public sealed class EventsOpenApiOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.DeclaringType != typeof(EventsController))
        {
            return;
        }

        operation.OperationId = "searchEvents";
        foreach (var parameter in operation.Parameters)
        {
            switch (parameter.Name)
            {
                case "projectId":
                    parameter.Required = true;
                    parameter.Schema = new OpenApiSchema { Type = "string", Format = "uuid" };
                    break;
                case "instanceId":
                    parameter.Schema = new OpenApiSchema { Type = "string", Format = "uuid" };
                    break;
                case "category":
                    parameter.Schema = new OpenApiSchema
                    {
                        Type = "string",
                        Enum = new List<IOpenApiAny>
                        {
                            new OpenApiString("SECURITY"),
                            new OpenApiString("CONFIGURATION"),
                            new OpenApiString("PROCESS")
                        }
                    };
                    break;
                case "from":
                case "to":
                    parameter.Schema = new OpenApiSchema { Type = "string", Format = "date-time" };
                    break;
                case "page":
                    parameter.Schema = new OpenApiSchema
                    {
                        Type = "integer",
                        Minimum = 1,
                        Maximum = AuditEventQuery.MaxPage,
                        Default = new OpenApiInteger(1)
                    };
                    break;
                case "pageSize":
                    parameter.Schema = new OpenApiSchema
                    {
                        Type = "integer",
                        Minimum = 1,
                        Maximum = AuditEventQuery.MaxPageSize,
                        Default = new OpenApiInteger(AuditEventQuery.DefaultPageSize)
                    };
                    break;
            }
        }
    }
}
