using System;
using System.Data.SqlClient;
using System.Diagnostics;
using System.Reflection;

internal static class EditionIsolationSmoke
{
    static int checks;
    static void Check(bool condition, string reason) { checks++; if (!condition) throw new Exception(reason); }
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length != 2 || (args[1] != "Standard" && args[1] != "Online")) throw new ArgumentException("Expected executable path and edition.");
        var assembly = Assembly.LoadFrom(args[0]);
        var edition = assembly.GetType("RestaurantPOS14.Configuration.ProductEdition", true);
        bool online = args[1] == "Online";
        Check((string)edition.GetField("Code").GetRawConstantValue() == args[1], "Wrong compiled edition");
        Check((bool)edition.GetField("SupportsOnlineOrdering").GetRawConstantValue() == online, "Wrong online capability");
        Check((string)edition.GetField("SettingsDirectoryName").GetRawConstantValue() == (online ? "RestaurantPOS14.Online" : "RestaurantPOS14"), "Settings folders are not isolated");
        var version = FileVersionInfo.GetVersionInfo(args[0]);
        Check(version.FileVersion == "14.1.5.20" && version.ProductName == "Restaurant POS " + args[1], "Wrong edition file identity");
        Check(assembly.GetName().Version.ToString() == "14.1.5.0", "Crystal/licensing assembly identity changed");
        var flags = assembly.GetType("RestaurantPOS14.Configuration.FeatureFlags", true);
        var instance = Activator.CreateInstance(flags);
        flags.GetProperty("OnlineOrders").SetValue(instance, true, null);
        Check((bool)flags.GetProperty("OnlineOrders").GetValue(instance, null) == online, "Standard can enable online ordering through settings");
        if (!online)
        {
            var host = assembly.GetType("RestaurantPOS14.OnlineOrdering.OnlineOrderHost", true);
            Check(host.GetMethod("Attach").Invoke(null, new object[] { null }) == null, "Standard starts an online host");
            bool refused = false;
            using (var connection = new SqlConnection())
                try { assembly.GetType("RestaurantPOS14.OnlineOrdering.OnlineStore", true).GetMethod("EnsureSchema").Invoke(null, new object[] { connection }); }
                catch (TargetInvocationException ex) { refused = ex.InnerException is InvalidOperationException && ex.InnerException.Message.Contains("Online edition"); }
            Check(refused, "Standard can create online storage");
        }
        Console.WriteLine("PASS|EditionIsolation|" + args[1] + "|Checks=" + checks + "|NoDatabaseOrProfileWrites");
    }
}
