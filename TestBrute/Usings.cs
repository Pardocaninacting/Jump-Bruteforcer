global using Xunit;

// The WPF application and its cached map images are shared by the search tests.
[assembly: CollectionBehavior(DisableTestParallelization = true)]
