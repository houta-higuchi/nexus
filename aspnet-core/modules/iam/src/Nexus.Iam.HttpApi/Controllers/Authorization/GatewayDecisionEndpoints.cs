namespace Nexus.Iam.HttpApi.Authorization;

public static class GatewayDecisionEndpoints
{
    public static void MapGatewayDecisions(this WebApplication app)
    {
        app.MapGet("/authorization/v1/applications/{application}/routes",
            (GatewayDecision handler, HttpContext context, string application) => handler.RoutesAsync(context, application));
        app.MapPost("/authorization/v1/decisions",
            (GatewayDecision handler, HttpContext context) => handler.DecideAsync(context));
    }
}
