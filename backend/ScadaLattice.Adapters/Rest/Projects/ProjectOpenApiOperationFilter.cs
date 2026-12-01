using Microsoft.OpenApi.Any;
using Microsoft.OpenApi.Models;
using ScadaLattice.Adapters.Rest.Errors;
using ScadaLattice.Adapters.Rest.ProjectTransfer;
using ScadaLattice.Application.Projects;
using ScadaLattice.Application.ProjectTransfer;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace ScadaLattice.Adapters.Rest.Projects;

/// <summary>
/// Documents shared SC-01 header requirements and dependency errors without changing MVC validation.
/// </summary>
public sealed class ProjectOpenApiOperationFilter : IOperationFilter
{
    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var isTransfer = context.MethodInfo.DeclaringType == typeof(ProjectTransferController);
        if (context.MethodInfo.DeclaringType != typeof(ProjectsController) && !isTransfer)
        {
            return;
        }

        operation.OperationId = context.MethodInfo.Name switch
        {
            "CreateAsync" => "createProject",
            "GetAsync" => "getProject",
            "ListAsync" => "listProjects",
            "CopyAsync" => "copyProject",
            "ExportAsync" => "exportProject",
            "ImportAsync" => "importProject",
            _ => operation.OperationId
        };

        var key = operation.Parameters.FirstOrDefault(parameter =>
            parameter.In == ParameterLocation.Header
            && string.Equals(parameter.Name, "Idempotency-Key", StringComparison.OrdinalIgnoreCase));
        if (key is not null)
        {
            key.Required = true;
            key.Description = "Exactly one retry key, scoped to the authenticated user and operation. "
                + "Matching retries reuse the saved result; changed request data returns 409. "
                + "Keys are case-sensitive and are not trimmed.";
            key.Schema = new OpenApiSchema
            {
                Type = "string",
                MinLength = 1,
                MaxLength = IdempotencyKeyRules.MaxLength,
                Pattern = "^[A-Za-z0-9._:-]+$"
            };

            operation.Responses["415"] = ErrorResponse(
                "The request content type is not supported (UNSUPPORTED_MEDIA_TYPE).", context);
        }

        operation.Responses["405"] = ErrorResponse(
            "The HTTP method is not supported for this resource (METHOD_NOT_ALLOWED).", context);
        operation.Responses["503"] = ErrorResponse(
            "A service required to complete the operation is unavailable (DEPENDENCY_UNAVAILABLE).", context);

        foreach (var response in operation.Responses)
        {
            if (int.TryParse(response.Key, out var status) && status >= 400 && status < 600)
            {
                response.Value.Headers["X-Correlation-ID"] = new OpenApiHeader
                {
                    Description = "Correlation identifier shared with error.correlationId.",
                    Schema = new OpenApiSchema { Type = "string" }
                };

                if (response.Value.Content.TryGetValue("application/json", out var content))
                {
                    var example = response.Key switch
                    {
                        "400" => ErrorExample("VALIDATION_ERROR", "A valid Idempotency-Key header is required.",
                            new OpenApiObject
                            {
                                ["reasonCode"] = new OpenApiString("IDEMPOTENCY_KEY_INVALID"),
                                ["Idempotency-Key"] = new OpenApiArray { new OpenApiString("A valid idempotency key is required.") }
                            }),
                        "401" => ErrorExample("UNAUTHENTICATED", "Authentication is required."),
                        "403" => ErrorExample("FORBIDDEN", "You do not have permission to perform this operation."),
                        "404" => ErrorExample("NOT_FOUND", "Project was not found."),
                        "405" => ErrorExample("METHOD_NOT_ALLOWED", "The HTTP method is not supported for this resource."),
                        "409" => ErrorExample("CONFLICT", "The idempotency key has already been used with different request data.",
                            new OpenApiObject { ["reasonCode"] = new OpenApiString("IDEMPOTENCY_CONFLICT") }),
                        "415" => ErrorExample("UNSUPPORTED_MEDIA_TYPE", "The request content type is not supported. Use application/json."),
                        "422" => ErrorExample("DOMAIN_RULE", "The operation violates a project rule.",
                            new OpenApiObject { ["domainCode"] = new OpenApiString("INVALID_PROJECT_STATE") }),
                        "500" => ErrorExample("INTERNAL_ERROR", "An unexpected error occurred."),
                        "503" => ErrorExample("DEPENDENCY_UNAVAILABLE", "A service required to complete the operation is unavailable."),
                        _ => null
                    };
                    if (example is not null)
                    {
                        content.Example = example;
                    }
                }
            }
        }

        if (isTransfer)
        {
            ApplyTransfer(operation, context);
        }
    }

    private static void ApplyTransfer(OpenApiOperation operation, OperationFilterContext context)
    {
        if (context.MethodInfo.Name == "ExportAsync")
        {
            operation.Responses["200"] = new OpenApiResponse
            {
                Description = "Project export file (format scadalattice-project, schema version 1.0).",
                Content = new Dictionary<string, OpenApiMediaType>
                {
                    ["application/json"] = new() { Schema = new OpenApiSchema { Type = "object" }, Example = ExportExample() }
                }
            };
            return;
        }

        operation.RequestBody = new OpenApiRequestBody
        {
            Required = true,
            Description = $"An export file as produced by exportProject, at most {ImportProjectHandler.MaxContentBytes} bytes.",
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new() { Schema = new OpenApiSchema { Type = "object" }, Example = ExportExample() }
            }
        };

        var name = operation.Parameters.FirstOrDefault(parameter =>
            parameter.In == ParameterLocation.Query && string.Equals(parameter.Name, "name", StringComparison.Ordinal));
        if (name is not null)
        {
            name.Description = "Name of the new project. When omitted, the project name stored in the file is used.";
        }

        SetExample(operation, "400", ErrorExample("VALIDATION_ERROR", "The import file does not match the project export format.",
            new OpenApiObject
            {
                ["reasonCode"] = new OpenApiString(ImportFormatException.ErrorCode),
                ["errors"] = new OpenApiArray
                {
                    new OpenApiObject
                    {
                        ["path"] = new OpenApiString("$.exportedAt"),
                        ["message"] = new OpenApiString("A UTC timestamp is required.")
                    }
                }
            }));
        SetExample(operation, "413", ErrorExample("VALIDATION_ERROR", "The import file is too large.",
            new OpenApiObject { ["reasonCode"] = new OpenApiString(ImportTooLargeException.ErrorCode) }));
        SetExample(operation, "422", ErrorExample("DOMAIN_RULE", "Project export schema version is not supported.",
            new OpenApiObject
            {
                ["domainCode"] = new OpenApiString(UnsupportedSchemaVersionException.ErrorCode),
                ["supportedVersions"] = new OpenApiArray { new OpenApiString(ProjectExportFormat.CurrentSchemaVersion) }
            }));
    }

    private static void SetExample(OpenApiOperation operation, string status, OpenApiObject example)
    {
        if (operation.Responses.TryGetValue(status, out var response)
            && response.Content.TryGetValue("application/json", out var content))
        {
            content.Example = example;
        }
    }

    private static OpenApiObject ExportExample()
    {
        var document = new ProjectExportDocument(
            ProjectExportFormat.Name,
            ProjectExportFormat.CurrentSchemaVersion,
            new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero),
            new ProjectExportSource(Guid.Parse("6f1c2b7e-1d2a-4c3b-9e8f-0a1b2c3d4e5f"), "Postrojenje A", 7),
            Array.Empty<ProjectExportSection>());

        return new OpenApiObject
        {
            ["format"] = new OpenApiString(document.Format),
            ["schemaVersion"] = new OpenApiString(document.SchemaVersion),
            ["exportedAt"] = new OpenApiString("2026-12-01T12:00:00+00:00"),
            ["source"] = new OpenApiObject
            {
                ["projectId"] = new OpenApiString(document.Source.ProjectId.ToString("D")),
                ["name"] = new OpenApiString(document.Source.Name),
                ["configVersion"] = new OpenApiInteger(document.Source.ConfigVersion)
            },
            ["sections"] = new OpenApiArray(),
            ["checksum"] = new OpenApiString(ProjectExportDocumentWriter.ComputeChecksum(document))
        };
    }

    private static OpenApiResponse ErrorResponse(string description, OperationFilterContext context) =>
        new()
        {
            Description = description,
            Content = new Dictionary<string, OpenApiMediaType>
            {
                ["application/json"] = new()
                {
                    Schema = context.SchemaGenerator.GenerateSchema(typeof(ApiErrorResponse), context.SchemaRepository)
                }
            }
        };

    private static OpenApiObject ErrorExample(string code, string message, OpenApiObject? details = null) =>
        new()
        {
            ["error"] = new OpenApiObject
            {
                ["code"] = new OpenApiString(code),
                ["message"] = new OpenApiString(message),
                ["correlationId"] = new OpenApiString("req-001"),
                ["details"] = details is null ? new OpenApiNull() : details
            }
        };
}
