```

BenchmarkDotNet v0.16.0-preview.1, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
Intel Xeon 6975P-C 3.26GHz, 1 CPU, 4 logical and 2 physical cores
Memory: 15.33 GB Total, 8.58 GB Available
.NET SDK 10.0.405
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method                           | Mean     | Ratio | Allocated | Alloc Ratio |
|--------------------------------- |---------:|------:|----------:|------------:|
| &#39;Manual LINQ&#39;                    | 874.6 μs |  1.00 |  67.76 KB |        1.00 |
| &#39;EricksonLopez: QuerySpec.Apply&#39; | 743.5 μs |  0.85 |  72.94 KB |        1.08 |
