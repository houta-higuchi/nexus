namespace Nexus.File.Files;

public sealed class FileRetention
{
    private int _intervalSeconds = 60;
    private int _recycleDays = 30;
    private int _taskDays = 90;
    private int _historyDays = 180;

    public FileRetention()
    {
    }

    public int IntervalSeconds
    {
        get { return _intervalSeconds; }
        set { _intervalSeconds = value; }
    }

    public int RecycleDays
    {
        get { return _recycleDays; }
        set { _recycleDays = value; }
    }

    public int TaskDays
    {
        get { return _taskDays; }
        set { _taskDays = value; }
    }

    public int HistoryDays
    {
        get { return _historyDays; }
        set { _historyDays = value; }
    }

    public DateTime DeletedBefore(DateTime now) => now.AddDays(-RecycleDays);
    public DateTime FinishedBefore(DateTime now) => now.AddDays(-TaskDays);
    public DateTime PurgedBefore(DateTime now) => now.AddDays(-HistoryDays);
    public DateTime UnreferencedBefore(DateTime now) => now.AddHours(-24);
}
