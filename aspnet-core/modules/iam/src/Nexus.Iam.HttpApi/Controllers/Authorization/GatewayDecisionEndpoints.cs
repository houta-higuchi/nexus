namespace Nexus.Iam.HttpApi.Authorization;

public static class GatewayDecisionEndpoints
{
    public static void MapGatewayDecisions(this WebApplication app)
    {
        app.MapGet("/authorization/v1/applications/{application}/routes",
            (GatewayDecision handler, Machines.MachineDecision machines, HttpContext context, string application) =>
                machines.Authenticate(context) is { } executor ? machines.RoutesAsync(context, executor, application)
                    : handler.RoutesAsync(context, application));
        app.MapPost("/authorization/v1/private-attachments-delegations",
            (FileQaDelegatedDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.EvaluateAsync(context, machines.Authenticate(context), true, group: "Attachment"));
        app.MapPost("/authorization/v1/private-attachments-decisions",
            (FileQaDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.DecideAsync(context, machines.Authenticate(context), "Attachment"));
        app.MapPost("/authorization/v1/statistics-delegations",
            (FileQaDelegatedDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.EvaluateAsync(context, machines.Authenticate(context), true, group: "Statistics"));
        app.MapPost("/authorization/v1/statistics-decisions",
            (FileQaDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.DecideAsync(context, machines.Authenticate(context), "Statistics"));
        app.MapPost("/authorization/v1/file-qa-delegations",
            (FileQaDelegatedDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.EvaluateAsync(context, machines.Authenticate(context), true));
        app.MapPost("/authorization/v1/file-qa-decisions",
            (FileQaDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.DecideAsync(context, machines.Authenticate(context)));
        app.MapPost("/authorization/v1/file-version-decisions",
            (FileVersionDecision handler, Machines.MachineDecision machines, HttpContext context) =>
                handler.DecideAsync(context, machines.Authenticate(context)));
        app.MapPost("/authorization/v1/decisions",
            (GatewayDecision handler, Machines.MachineDecision machines, HttpContext context) =>
            {
                var executor = machines.Authenticate(context);
                if (executor?["VersionGrants"] != null || executor?["FileQaProfile"] != null ||
                    executor?["AttachmentProfile"] != null || executor?["StatisticsProfile"] != null)
                    return Task.FromResult<IResult>(Results.Json(new { code = "Operation", correlationId = context.TraceIdentifier }, statusCode: 403));
                if (executor == null) return handler.DecideAsync(context);
                return executor["ReadApi"] == null
                    ? machines.DecideAsync(context, executor)
                    : handler.DecideAsync(context, executor);
            });
    }
}
