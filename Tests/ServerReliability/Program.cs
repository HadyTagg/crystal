// All scenarios run against disposable in-memory objects, synthetic worker
// threads and temporary save fixtures, never a live Crystal world.
int checks = RequestChecks.Run();
void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
    checks++;
}
NpcVisibilityChecks.Run(Check);
MonsterWorkerChecks.Run(Check);
AccountSaveChecks.Run(Check);
Console.WriteLine($"PASS: {checks} server reliability checks.");
