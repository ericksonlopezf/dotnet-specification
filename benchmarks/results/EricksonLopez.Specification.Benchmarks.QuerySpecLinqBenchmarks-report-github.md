```

BenchmarkDotNet v0.16.0-preview.1, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 3.23GHz, 1 CPU, 4 logical and 2 physical cores
Memory: 15.61 GB Total, 9.62 GB Available
.NET SDK 10.0.405
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method                           | Mean       | Ratio | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |-----------:|------:|-------:|-------:|----------:|------------:|
| &#39;Manual LINQ&#39;                    | 1,109.5 μs |  1.00 | 3.9063 | 1.9531 |  67.95 KB |        1.00 |
| &#39;EricksonLopez: QuerySpec.Apply&#39; |   966.7 μs |  0.87 | 3.9063 | 2.9297 |  73.17 KB |        1.08 |
