// Only one WPF Application can exist per process, and several test classes create it when it is missing.
// Running the test classes one after another keeps two of them from creating it at the same time.
[assembly: Xunit.CollectionBehavior(DisableTestParallelization = true)]
