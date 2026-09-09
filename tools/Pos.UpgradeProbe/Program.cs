using Pos.UpgradeProbe;

if (args.Length != 2 || args[0] is not ("seed" or "verify" or "verify-backup"))
{
    Console.Error.WriteLine("Usage: Pos.UpgradeProbe <seed|verify|verify-backup> <data-directory-or-backup-db>");
    return 64;
}

return await UpgradeProbeRunner.ExecuteAsync(args[0], args[1]);
