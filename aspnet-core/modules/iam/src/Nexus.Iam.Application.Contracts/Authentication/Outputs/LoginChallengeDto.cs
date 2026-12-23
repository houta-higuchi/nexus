namespace Nexus.Iam.Authentication;

public sealed class LoginChallengeDto
{
    private readonly string _step;
    private readonly bool _invalid;

    public LoginChallengeDto(string step, bool invalid = false)
    {
        _step = step;
        _invalid = invalid;
    }

    public string Step
    {
        get { return _step; }
    }

    public bool Invalid
    {
        get { return _invalid; }
    }
}
