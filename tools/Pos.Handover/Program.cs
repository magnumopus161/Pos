using Pos.Data;

// Offline administrator utility. Never expose these operations on an unauthenticated LAN endpoint.
try
{
    if (args.Length == 7 && args[0] == "freeze" && args[1] == "--data" &&
        args[3] == "--backup-out" && args[5] == "--target" &&
        args[2].Length > 0 && args[4].Length > 0 && args[6].Length > 0)
    {
        var data = Path.GetFullPath(args[2]);
        var backup = Path.GetFullPath(args[4]);
        Console.WriteLine($"Source: {data}\nBackup destination: {backup}\nReplacement: {args[6]}");
        Console.WriteLine("Close the source POS. Reconcile pending payments first. This will write an external startup fence.");
        Console.Write("Type RETIRE OLD SERVER to proceed: ");
        if (Console.ReadLine() != "RETIRE OLD SERVER")
        {
            Console.Error.WriteLine("Cancelled; nothing was frozen.");
            return 2;
        }
        var (receipt, package) = await LocalHandoverFence.FreezeWithBackupAsync(data, args[6], backup);
        Console.WriteLine($"FROZEN. Backup: {package}\nSHA-256: {receipt.BackupSha256}\nReceipt ID: {receipt.Id}");
        Console.WriteLine($"Transfer the backup AND receipt file securely: {LocalHandoverFence.MarkerPath(data)}");
        Console.WriteLine("Keep the old server stopped. Never operate both copies.");
        return 0;
    }
    if (args.Length == 9 && args[0] == "activate" && args[1] == "--data" &&
        args[3] == "--backup" && args[5] == "--receipt" && args[7] == "--id" &&
        args.Skip(1).All(x => x.Length > 0))
    {
        var target = Path.GetFullPath(args[2]);
        Console.WriteLine($"Fresh target: {target}\nBackup: {Path.GetFullPath(args[4])}\nReceipt: {Path.GetFullPath(args[6])}");
        Console.WriteLine("Verify the old POS is STOPPED and FROZEN; this receipt is not a cryptographic signature.");
        Console.Write("Type ACTIVATE REPLACEMENT to proceed: ");
        if (Console.ReadLine() != "ACTIVATE REPLACEMENT")
        {
            Console.Error.WriteLine("Cancelled; no target was activated.");
            return 2;
        }
        var receipt = await LocalHandoverFence.ActivateFreshTargetAsync(target, args[4], args[6], args[8]);
        Console.WriteLine($"IMPORTED to fresh target. Receipt: {receipt.Id}");
        Console.WriteLine("Start only the replacement POS; configure local backup destination and provider secrets, then check data/licence/users/payments before sales.");
        return 0;
    }
    Console.Error.WriteLine("Usage: Pos.Handover freeze --data <source-POS-directory> --backup-out <external-directory> --target <server-note>");
    Console.Error.WriteLine("   or: Pos.Handover activate --data <NEW-target-POS-directory> --backup <package.bbbackup> --receipt <source-marker-file> --id <receipt-id>");
    return 2;
}
catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                              InvalidOperationException or ArgumentException or System.Text.Json.JsonException)
{
    Console.Error.WriteLine($"Handover refused: {error.Message}");
    return 1;
}

// Public marker lets the integration test locate the built executable without hard-coded paths.
public static class HandoverToolAssemblyMarker { }
