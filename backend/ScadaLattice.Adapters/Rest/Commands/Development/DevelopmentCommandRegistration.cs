using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc.Controllers;
using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Simulators;
using ScadaLattice.Domain.Commands;
using ScadaLattice.Domain.Commands.Interlocks;
using ScadaLattice.Domain.Simulators;
using ScadaLattice.Infrastructure.Commands;
using ScadaLattice.Infrastructure.Commands.Development;
using ScadaLattice.Infrastructure.SimulatorRegistry;
using ScadaLattice.Simulators.Sdk;
using ScadaLattice.Simulators.Tank;

namespace ScadaLattice.Adapters.Rest.Commands.Development;

public static class DevelopmentCommandRegistration
{
    public static IMvcBuilder AddDevelopmentCommands(this IMvcBuilder mvc, IHostEnvironment environment,
        IConfigurationSection configuration)
    {
        if (!environment.IsDevelopment())
        {
            throw new InvalidOperationException("The command demonstration requires the Development environment.");
        }

        var services = mvc.Services;
        services.AddSingleton(new DemoCredentials(configuration["OperatorToken"], configuration["ViewerToken"]));
        services.AddInMemorySimulatorRegistry();
        services.AddSingleton<ISimulatorModelFactory, TankModelFactory>();
        services.AddSingleton(new DevelopmentCommandAccess(DevelopmentCommandDemo.ProjectId));
        services.AddSingleton<ICommandAuthorizationPort>(provider => provider.GetRequiredService<DevelopmentCommandAccess>());
        services.AddSingleton<DevelopmentCommandAudit>();
        services.AddSingleton<ICommandAuditPort>(provider => provider.GetRequiredService<DevelopmentCommandAudit>());
        services.AddSingleton<DevelopmentCommandRuntime>();
        services.AddSingleton<IInstanceCommandGateway>(provider => provider.GetRequiredService<DevelopmentCommandRuntime>());
        services.AddSingleton<ICommandTargetReader>(provider => provider.GetRequiredService<DevelopmentCommandRuntime>());
        services.AddSingleton<ICurrentTagValues>(provider => provider.GetRequiredService<DevelopmentCommandRuntime>());
        services.AddSingleton<IInterlockRuleRepository, InMemoryInterlockRuleRepository>();
        services.AddSingleton<ICommandExecutionRepository, InMemoryCommandExecutionRepository>();
        services.AddSingleton<ICommandIdempotencyPort, InMemoryCommandIdempotency>();
        return mvc.AddCommandApi();
    }

    public static Task SeedDevelopmentCommandsAsync(this IServiceProvider services, CancellationToken cancellationToken = default) =>
        DevelopmentCommandDemo.SeedAsync(services.GetRequiredService<ISimulatorInstanceRepository>(),
            services.GetRequiredService<ISimulatorCatalog>(),
            services.GetRequiredService<DevelopmentCommandRuntime>(),
            services.GetRequiredService<IInterlockRuleRepository>(), cancellationToken);

    public static IApplicationBuilder UseDevelopmentCommandIdentity(this IApplicationBuilder app)
    {
        var credentials = app.ApplicationServices.GetRequiredService<DemoCredentials>();
        return app.Use(async (context, next) =>
        {
            var action = context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>();
            var address = context.Connection.RemoteIpAddress;
            if (action?.ControllerTypeInfo == typeof(CommandsController)
                && address is not null && IsLoopback(address)
                && !context.User.Identities.Any(identity => identity.IsAuthenticated))
            {
                var user = credentials.GetUser(context.Request.Headers.Authorization);
                if (user is not null)
                {
                    context.User = new ClaimsPrincipal(new ClaimsIdentity(
                        [new Claim(ClaimTypes.NameIdentifier, user)], "sc06-demo"));
                }
            }

            await next(context);
        });
    }

    private static bool IsLoopback(IPAddress address) =>
        IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address);

    private sealed class DemoCredentials
    {
        private readonly byte[] _operator;
        private readonly byte[] _viewer;

        public DemoCredentials(string? operatorToken, string? viewerToken)
        {
            if (string.IsNullOrWhiteSpace(operatorToken) || string.IsNullOrWhiteSpace(viewerToken)
                || string.Equals(operatorToken, viewerToken, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("Configure distinct Commands:OperatorToken and Commands:ViewerToken values for the command demo.");
            }

            _operator = Hash(operatorToken);
            _viewer = Hash(viewerToken);
        }

        public string? GetUser(string? header)
        {
            if (!AuthenticationHeaderValue.TryParse(header, out var authorization)
                || !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase)
                || string.IsNullOrEmpty(authorization.Parameter))
            {
                return null;
            }

            var supplied = Hash(authorization.Parameter);
            if (CryptographicOperations.FixedTimeEquals(supplied, _operator))
            {
                return DevelopmentCommandAccess.Operator;
            }

            return CryptographicOperations.FixedTimeEquals(supplied, _viewer) ? DevelopmentCommandAccess.Viewer : null;
        }

        private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));
    }
}
