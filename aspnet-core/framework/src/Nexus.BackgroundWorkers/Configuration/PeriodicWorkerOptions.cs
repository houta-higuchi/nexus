namespace Nexus.BackgroundWorkers.Configuration;

public sealed class PeriodicWorkerOptions<TJob>
{
    private TimeSpan period = TimeSpan.FromDays(1);
    private bool runOnStart = true;
    private bool useTransactionalUnitOfWork;

    public PeriodicWorkerOptions()
    {
    }

    public TimeSpan Period
    {
        get { return period; }
        set { period = value; }
    }

    public bool RunOnStart
    {
        get { return runOnStart; }
        set { runOnStart = value; }
    }

    public bool UseTransactionalUnitOfWork
    {
        get { return useTransactionalUnitOfWork; }
        set { useTransactionalUnitOfWork = value; }
    }
}
