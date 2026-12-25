// SPDX-License-Identifier: GPL-3.0-only
using Server;
using Server.MirEnvir;

internal static class AccountSaveChecks
{
    public static void Run(Action<bool, string> check)
    {
        var oldDirectory = Directory.GetCurrentDirectory();
        var folder = Directory.CreateTempSubdirectory("crystal-account-save-");
        try
        {
            Directory.SetCurrentDirectory(folder.FullName);
            var world = new Envir { NextAccountID = 101 };

            void WaitForSave()
            {
                check(SpinWait.SpinUntil(() => !world.Saving, TimeSpan.FromSeconds(5)),
                    "account save must release its in-progress flag");
            }

            byte[] Primary() => File.ReadAllBytes(Envir.AccountPath);
            int AccountId(byte[] bytes)
            {
                using var reader = new BinaryReader(new MemoryStream(bytes));
                check(reader.ReadInt32() == Envir.Version && reader.ReadInt32() == Envir.CustomVersion,
                    "account save file keeps its existing version header");
                return reader.ReadInt32();
            }

            // First save and a normal periodic save, with exact snapshot/backup identity.
            world.SaveAccounts();
            var first = Primary();
            check(AccountId(first) == 101 && !world.Saving, "fresh synchronous save works");
            world.NextAccountID = 102;
            world.BeginSaveAccounts();
            world.NextAccountID = 103; // Disk worker must not read mutable game state.
            WaitForSave();
            var second = Primary();
            check(AccountId(second) == 102 && Directory.GetFiles(Envir.AccountsBackUpPath, "Accounts *.bak")
                .Single() is var firstBackup && File.ReadAllBytes(firstBackup).SequenceEqual(first),
                "periodic save publishes exactly the calling-thread snapshot and preserves old primary");

            world.BeginSaveAccounts();
            WaitForSave();
            var third = Primary();
            var backups = Directory.GetFiles(Envir.AccountsBackUpPath, "Accounts *.bak");
            check(AccountId(third) == 103 && backups.Length == 2 &&
                backups.Any(p => File.ReadAllBytes(p).SequenceEqual(first)) &&
                backups.Any(p => File.ReadAllBytes(p).SequenceEqual(second)),
                "same-second backups are retained rather than overwritten");

            // Reproduce the original filesystem failure: n is not a writable file.
            Directory.CreateDirectory(Envir.AccountPath + "n");
            world.NextAccountID = 104;
            world.BeginSaveAccounts();
            WaitForSave();
            check(Primary().SequenceEqual(third) && Directory.Exists(Envir.AccountPath + "n"),
                "failed periodic staging leaves primary and unrelated obstruction intact");
            world.SaveAccounts();
            check(!world.Saving && Primary().SequenceEqual(third),
                "failed synchronous staging leaves primary intact and releases flag");
            Directory.Delete(Envir.AccountPath + "n");

            // Force a backup failure after the new snapshot was staged.
            var safeBackups = Path.GetFullPath("saved-backups");
            Directory.Move(Envir.AccountsBackUpPath, safeBackups);
            File.WriteAllText(Envir.AccountsBackUpPath, "blocked backup folder fixture");
            world.BeginSaveAccounts();
            WaitForSave();
            check(Primary().SequenceEqual(third) && !File.Exists(Envir.AccountPath + "n"),
                "backup failure must not commit new primary and must remove its own staged file");
            File.Delete(Envir.AccountsBackUpPath);
            Directory.Move(safeBackups, Envir.AccountsBackUpPath);

            // Serialization fault must not poison either save path.
            world.AccountList.Add(null);
            world.BeginSaveAccounts();
            WaitForSave();
            check(Primary().SequenceEqual(third), "snapshot serialization failure preserves primary");
            world.SaveAccounts();
            check(!world.Saving && Primary().SequenceEqual(third) && !File.Exists(Envir.AccountPath + "n"),
                "synchronous serialization failure preserves primary and removes partial staging");
            world.AccountList.Clear();

            // Recovered retry and shutdown-style synchronous save after periodic save.
            world.NextAccountID = 105;
            world.BeginSaveAccounts();
            world.NextAccountID = 106;
            var finalSave = Task.Run(world.SaveAccounts);
            check(finalSave.Wait(TimeSpan.FromSeconds(5)), "synchronous save must not race or wedge on periodic save");
            check(!world.Saving && AccountId(Primary()) == 106 && !File.Exists(Envir.AccountPath + "n"),
                "latest synchronous save wins after pending periodic save");
            var loaded = new Envir();
            loaded.LoadAccounts();
            check(loaded.NextAccountID == 106, "saved account data loads through normal reader");

            // Missing primary from interrupted legacy rename must never become an empty db.
            File.Move(Envir.AccountPath, Envir.AccountPath + "o");
            bool refused = false;
            try { new Envir().LoadAccounts(); }
            catch (IOException) { refused = true; }
            check(refused && !File.Exists(Envir.AccountPath) && File.Exists(Envir.AccountPath + "o"),
                "loader refuses silent empty database creation when legacy backup exists");
            world.SaveAccounts();
            check(!File.Exists(Envir.AccountPath) && !world.Saving,
                "sync save cannot silently initialize over recovery artifacts");
            world.BeginSaveAccounts();
            WaitForSave();
            check(!File.Exists(Envir.AccountPath) && File.Exists(Envir.AccountPath + "o"),
                "periodic save cannot silently initialize over recovery artifacts");

            // Date-stamped backups alone are also sufficient to require recovery.
            File.Delete(Envir.AccountPath + "o");
            refused = false;
            try { new Envir().LoadAccounts(); }
            catch (IOException) { refused = true; }
            check(refused && !File.Exists(Envir.AccountPath),
                "loader refuses silent empty database creation when historical backups exist");
        }
        finally
        {
            Directory.SetCurrentDirectory(oldDirectory);
            folder.Delete(true);
        }
    }
}
