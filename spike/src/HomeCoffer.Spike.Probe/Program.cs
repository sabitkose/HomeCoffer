using HomeCoffer.Spike.Core;

Console.WriteLine($"Environment: {CoreChecks.Environment}");
var results = CoreChecks.RunAll();
foreach (var r in results)
    Console.WriteLine(r);

var failed = results.Count(r => !r.Passed);
Console.WriteLine($"{results.Count - failed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
