using BenchmarkDotNet.Running;
using Beskar.Money.Benchmarks;

BenchmarkSwitcher.FromAssembly(typeof(MoneyHotPathBenchmarks).Assembly).Run(args);
