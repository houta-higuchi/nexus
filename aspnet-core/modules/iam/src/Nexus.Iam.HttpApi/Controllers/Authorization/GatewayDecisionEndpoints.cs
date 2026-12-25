namespace Nexus.Iam.HttpApi.Authorization;

public static class GatewayDecisionEndpoints
{
    public static void MapGatewayDecisions(this WebApplication app)
    {
        app.MapGet("/authorization/v1/applications/{application}/routes",
            (GatewayDecision handler, Machines.MachineDecision machines, HttpContext context, string application) =>
                machines.Authenticate(context) is { } executor ? machines.RoutesAsync(context, executor, application)
                    : handler.RoutesAsync(context, application));
        app.MapPost("/authorization/v1/decisions",
            (GatewayDecision handler, Machines.MachineDecision machines, HttpContext context) =>
            {
                var executor = machines.Authenticate(context);
                if (executor == null) return handler.DecideAsync(context);
                return executor["ReadApi"] == null
                    ? machines.DecideAsync(context, executor)
                    : handler.DecideAsync(context, executor);
            });
    }
}
