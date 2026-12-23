namespace Nexus.Iam.Authentication;

public sealed class LoginResultDto
{
    private readonly LoginOutcome _outcome;
    private readonly Guid? _userId;
    private readonly Guid? _sessionId;
    private readonly LoginChallenge? _challenge;

    public LoginResultDto(LoginOutcome outcome, Guid? userId, Guid? sessionId, LoginChallenge? challenge)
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

    public LoginChallenge? Challenge
    {
        get { return _challenge; }
    }
}
