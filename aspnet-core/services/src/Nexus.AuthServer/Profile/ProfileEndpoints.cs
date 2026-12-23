using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Nexus.AuthServer.Authentication;
using Nexus.AuthServer.Logout;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authentication;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Volo.Abp.Identity;

namespace Nexus.AuthServer.Profile;

internal sealed class ProfileEndpoints
{
    private readonly ISessionLifecycleAppService sessions;
    private readonly BackchannelLogout logout;
    private readonly IAntiforgery csrf;
    private readonly ISecurityHistoryAppService history;
    private readonly IProfileAppService users;

    public ProfileEndpoints(
        ISessionLifecycleAppService sessions,
        BackchannelLogout logout,
        IAntiforgery csrf,
        ISecurityHistoryAppService history,
        IProfileAppService users)
    {
        this.sessions = sessions;
        this.logout = logout;
        this.csrf = csrf;
        this.history = history;
        this.users = users;
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal class Edit
    {
        private readonly string? _name;
        private readonly string? _email;
        private readonly string? _phoneNumber;

        public Edit(string? name, string? email, string? phoneNumber)
        {
            _name = name;
            _email = email;
            _phoneNumber = phoneNumber;
        }

        public string? Name
        {
            get { return _name; }
        }

        public string? Email
        {
            get { return _email; }
        }

        public string? PhoneNumber
        {
            get { return _phoneNumber; }
        }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal class ChangePassword
    {
        private readonly string? _password;
        private readonly string? _newPassword;

        public ChangePassword(string? password, string? newPassword)
        {
            _password = password;
            _newPassword = newPassword;
        }

        public string? Password
        {
            get { return _password; }
        }

        public string? NewPassword
        {
            get { return _newPassword; }
        }
    }

    internal static void Map(WebApplication app)
    {
        app.MapPost("/auth/logout", (ProfileEndpoints handler, HttpContext ctx) => handler.LogoutAsync(ctx))
            .AddEndpointFilter<ProfileFilter>();
        var group = app.MapGroup("/auth/profile").AddEndpointFilter<ProfileFilter>();
        group.MapGet("", (ProfileEndpoints handler, HttpContext ctx) => handler.Read(ctx));
        group.MapGet("/devices", (ProfileEndpoints handler, HttpContext ctx, int? page) => handler.DevicesAsync(ctx, page));
        group.MapPost("/devices/{id:guid}/logout", (ProfileEndpoints handler, HttpContext ctx, Guid id) =>
            handler.EndDeviceAsync(ctx, id));
        group.MapGet("/logins", (ProfileEndpoints handler, HttpContext ctx) => handler.LoginsAsync(ctx));
        group.MapPost("", (ProfileEndpoints handler, HttpContext ctx, Edit input) => handler.SaveAsync(ctx, input));
        group.MapPost("/password", (ProfileEndpoints handler, HttpContext ctx, ChangePassword input) =>
            handler.ChangePasswordAsync(ctx, input));
    }

    private async Task<IResult> LogoutAsync(HttpContext ctx)
    {
        if (await sessions.LogoutAsync(SessionClaims.Read(ctx.User), "SSO", ctx.RequestAborted) is not { } sid)
            return Results.Unauthorized();
        await logout.NotifyAsync(Owner(ctx).Id, sid, ctx.RequestAborted);
        await ctx.SignOutAsync(LoginEndpoints.Cookie);
        return Results.NoContent();
    }

    private IResult Read(HttpContext ctx)
    {
        var user = Owner(ctx);
        return Results.Ok(new
        {
            user.UserName, user.Name, email = user.Email,
            user.PhoneNumber, csrfToken = csrf.GetAndStoreTokens(ctx).RequestToken
        });
    }

    private async Task<IResult> DevicesAsync(HttpContext ctx, int? page) =>
        page is < 1 or > int.MaxValue / 20 ? Results.BadRequest() :
            Results.Ok(await sessions.OnlineAsync(Owner(ctx).Id, Guid.Parse(ctx.User.FindFirst("sid")!.Value),
                page ?? 1, ctx.RequestAborted));

    private async Task<IResult> LoginsAsync(HttpContext ctx) =>
        Results.Ok(await history.RecentAsync(Owner(ctx).Id, ctx.RequestAborted));

    private async Task<IResult> EndDeviceAsync(HttpContext ctx, Guid id)
    {
        var current = Guid.Parse(ctx.User.FindFirst("sid")!.Value);
        var owner = Owner(ctx).Id;
        if (!await sessions.EndDeviceAsync(owner, id, current, ctx.RequestAborted))
            return Results.NotFound();
        await logout.NotifyAsync(owner, id, ctx.RequestAborted);
        return Results.NoContent();
    }

    private static AuthorizedUserDto Owner(HttpContext ctx) => (AuthorizedUserDto)ctx.Items[typeof(AuthorizedUserDto)]!;

    private async Task<IResult> ChangePasswordAsync(HttpContext ctx, ChangePassword input)
    {
        var sid = Guid.Parse(ctx.User.FindFirst("sid")!.Value);
        return await users.ChangeOwnPasswordAsync(Owner(ctx).Id, sid, new ChangeOwnPasswordInput(input.Password, input.NewPassword), ctx.RequestAborted)
            ? Results.NoContent() : Results.BadRequest();
    }

    private async Task<IResult> SaveAsync(HttpContext ctx, Edit input)
    {
        var user = Owner(ctx);
        return await users.SaveOwnAsync(user.Id, new UpdateProfileInput(input.Name, input.Email, input.PhoneNumber), ctx.RequestAborted) switch
        {
            UserResult.Saved => Results.Ok(),
            UserResult.Duplicate => Results.Conflict(),
            _ => Results.BadRequest()
        };
    }
}
