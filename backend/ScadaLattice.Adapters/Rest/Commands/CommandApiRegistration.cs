using Microsoft.AspNetCore.Mvc.ApplicationModels;
using ScadaLattice.Application.Commands;

namespace ScadaLattice.Adapters.Rest.Commands;

public static class CommandApiRegistration
{
    public static IMvcBuilder AddCommandApi(this IMvcBuilder mvc)
    {
        mvc.Services.AddScoped<ExecuteSimulatorCommandHandler>();
        mvc.Services.AddScoped<GetCommandExecutionsHandler>();
        mvc.Services.AddScoped<ListCommandTargetsHandler>();
        mvc.Services.AddScoped<CommandInterlockGuard>();
        return mvc;
    }

    public static IMvcBuilder DisableCommandApi(this IMvcBuilder mvc) =>
        mvc.AddMvcOptions(options => options.Conventions.Add(new DisableCommandsConvention()));

    private sealed class DisableCommandsConvention : IApplicationModelConvention
    {
        public void Apply(ApplicationModel application)
        {
            var controller = application.Controllers.SingleOrDefault(model => model.ControllerType == typeof(CommandsController));
            if (controller is not null)
            {
                application.Controllers.Remove(controller);
            }
        }
    }
}
