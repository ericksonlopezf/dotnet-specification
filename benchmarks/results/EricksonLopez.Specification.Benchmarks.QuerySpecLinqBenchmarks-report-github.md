```

BenchmarkDotNet v0.16.0-preview.1, Linux Ubuntu 26.04.1 LTS (Resolute Raccoon)
AMD EPYC 7763 2.73GHz, 1 CPU, 4 logical and 2 physical cores
Memory: 15.61 GB Total, 9.01 GB Available
.NET SDK 10.0.405
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v3

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method                           | Mean       | Ratio | RatioSD | Gen0   | Gen1   | Allocated | Alloc Ratio |
|--------------------------------- |-----------:|------:|--------:|-------:|-------:|----------:|------------:|
| &#39;Manual LINQ&#39;                    | 1,123.0 μs |  1.00 |    0.00 | 3.9063 | 1.9531 |   68.1 KB |        1.00 |
| &#39;EricksonLopez: QuerySpec.Apply&#39; |   959.8 μs |  0.85 |    0.02 | 3.9063 | 2.9297 |  73.03 KB |        1.07 |
