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
| Method                                      | Mean       | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|-------------------------------------------- |-----------:|------:|--------:|-------:|----------:|------------:|
| &#39;Manual lambda&#39;                             |   510.5 ns |  1.00 |    0.00 | 0.0095 |     800 B |        1.00 |
| &#39;EricksonLopez: Specification.ToExpression&#39; | 1,054.6 ns |  2.07 |    0.02 | 0.0248 |    2152 B |        2.69 |
| &#39;EricksonLopez: Spec.For factory&#39;           | 1,073.4 ns |  2.10 |    0.01 | 0.0248 |    2168 B |        2.71 |
