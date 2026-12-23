namespace Nexus.Iam.Authentication;

public sealed class LoginResultDto
{
    private readonly LoginOutcome _outcome;
    private readonly Guid? _userId;
    private readonly Guid? _sessionId;
    private readonly LoginChallengeDto? _challenge;

    public LoginResultDto(LoginOutcome outcome, Guid? userId, Guid? sessionId, LoginChallengeDto? challenge)
    {
        _outcome = outcome;
        _userId = userId;
        _sessionId = sessionId;
        _challenge = challenge;
    }

    public LoginOutcome Outcome
    {
        get { return _outcome; }
    }

    public Guid? UserId
    {
        get { return _userId; }
    }

    public Guid? SessionId
    {
        get { return _sessionId; }
    }

    public LoginChallengeDto? Challenge
    {
        get { return _challenge; }
    }
}
