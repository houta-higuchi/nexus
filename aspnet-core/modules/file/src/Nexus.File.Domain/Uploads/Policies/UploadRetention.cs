namespace Nexus.File.Uploads;

public sealed class UploadRetention
{
    private int _idleHours = 24;
    private int _terminalDays = 30;

    private int _sessionDays = 7;
    private int _resultDays = 30;

    public int SessionDays
    {
        get { return _sessionDays; }
        set { _sessionDays = value; }
    }

    public int ResultDays
    {
        get { return _resultDays; }
        set { _resultDays = value; }
    }

    public UploadRetention()
    {
    }

    public int IdleHours
    {
        get { return _idleHours; }
        set { _idleHours = value; }
    }

    public int TerminalDays
    {
        get { return _terminalDays; }
        set { _terminalDays = value; }
    }
}
