// Copy to an ignored local .generated.cs file and fill only from a reviewed clean report.
// Never commit a customer's machine, recovery name or report as this template.
using System.Collections.Generic;
internal static class RecoveryActivationTarget
{
    internal const string Machine = "FILL_SQL_MACHINE_FROM_REVIEWED_REPORT";
    internal const string Instance = ""; // Empty only for the verified default MSSQLSERVER instance.
    internal const string Source = "FILL_EXACT_GENERATED_RECOVERY_DATABASE_FROM_REPORT";
    internal const string BackupFinished = "FILL_BACKUP_FINISH_yyyy-MM-dd HH:mm:ss";
    internal static Dictionary<string,long> Rows()
    {
        // Populate the actual table counts from the same reviewed report.
        return new Dictionary<string,long>();
    }
}
