namespace Nexus.Iam.Authentication;

public static class LoginResultMapper
{
    public static LoginResultDto MapUnsuccessful(LoginResult result)
    {
        if (result.Outcome == LoginOutcome.Success)
            throw new ArgumentException("A successful login requires a session.", nameof(result));

        var challenge = result.Outcome == LoginOutcome.Challenge
            ? new LoginChallengeDto("password", result.InvalidPasswordChange) : null;
        return new LoginResultDto(result.Outcome, null, null, challenge);
    }
}
