namespace Nexus.Iam.HttpApi.Host;

internal static class RegistrationEndpoints
{
    internal static void MapRegistration(this WebApplication app)
    {
        var apps = app.MapAdmin("/api/iam/applications", "IAM.Applications");
        apps.MapGet("", async (RegistrationService service, int? page, CancellationToken ct) =>
            page is < 1 or > 40000000 ? Results.BadRequest() :
                Results.Ok(await service.ApplicationsAsync(page ?? 1, ct)));
        apps.MapPost("", async (RegistrationService service, ApplicationInput input, CancellationToken ct) =>
            Respond(await service.SaveAsync(null, input, ct)));
        apps.MapPut("/{code}", async (RegistrationService service, string code, ApplicationInput input, CancellationToken ct) =>
            Respond(await service.SaveAsync(code, input, ct)));

        var clients = app.MapAdmin("/api/iam/clients", "IAM.Clients");
        clients.MapGet("", async (RegistrationService service, int? page, CancellationToken ct) =>
            page is < 1 or > 40000000 ? Results.BadRequest() :
                Results.Ok(await service.ClientsAsync(page ?? 1, ct)));
        clients.MapPost("", async (RegistrationService service, ClientInput input, CancellationToken ct) =>
        {
            var (result, secret) = await service.SaveClientAsync(null, input, ct);
            return secret == null ? Respond(result) : Results.Ok(new { secret });
        });
        clients.MapPost("/{id}/rotate", async (RegistrationService service, string id, CancellationToken ct) =>
            await service.RotateAsync(id, ct) is { } secret ? Results.Ok(new { secret }) : Results.NotFound());
        clients.MapPut("/{id}", async (RegistrationService service, string id, ClientInput input, CancellationToken ct) =>
            Respond((await service.SaveClientAsync(id, input, ct)).Result));
    }

    private static IResult Respond(UserResult result) => result switch
    {
        UserResult.Saved => Results.NoContent(),
        UserResult.Missing => Results.NotFound(),
        UserResult.Duplicate => AdminErrors.Conflict(AdminErrors.DuplicateIdentifier),
        _ => AdminErrors.BadRequest(AdminErrors.InvalidRegistration)
    };
}
