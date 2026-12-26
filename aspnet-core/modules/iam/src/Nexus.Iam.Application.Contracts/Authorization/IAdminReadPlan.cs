using System.Text.Json;

namespace Nexus.Iam.Authorization;

// Available only on an authorized endpoint decision. A missing or incomplete plan is a denial.
public interface IAdminReadPlan
{
    JsonElement RequireReadPlan(IReadOnlySet<string> capabilities);
}
