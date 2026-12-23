using Xunit;
using Xunit.Sdk;
using Xunit.v3;

// This suite runs one test at a time, on ONE thread that awaited work comes back to, on purpose. That thread plays the
// part of an application's UI thread.
//
// ONE TEST AT A TIME, because three things the suite touches are process-wide, not per-control: the fake
// IDisplayInformationExtension it registers with the platform's extensibility registry (one registration for the whole
// process, and DisplayInformation caches one instance per window id), the framework's application-wide resource
// dictionaries, which the add-in's default styles are resolved through, and the icon rasterisation cache, which is keyed
// by source, theme, size, scale and tint and shared by every icon in the process. A test that changes one of them and
// restores it in a finally is only safe if nothing else is running meanwhile. One collection for the whole assembly gives
// that; do not add [Collection] or [CollectionDefinition] to a class here - tests of a second collection would run while
// a test of the first one is waiting for something, and a collection with DisableParallelization runs outside the thread
// described next.
//
// ON ONE THREAD THAT AWAITED WORK COMES BACK TO, because the framework's object model is not thread-safe and an image is
// opened in the background. In an application the code after the framework's "await" runs on the UI thread, because that
// thread has a SynchronizationContext. A thread without one gets no such thing: the code runs on whichever pool thread is
// free, beside the test. MEASURED: with ParallelMode.None (no context), a tinted RasterIcon opened its BitmapImage twice,
// two pool threads stored the decoded size in that one object at the same moment, and the framework's array pool was
// handed the same array twice. From then on two unrelated objects shared one table of property values, and a test some
// way further on read null from a property it had just set.
//
// The aggressive algorithm is the one that gives tests a SynchronizationContext and threads of its own; MaxThreads = 1
// makes that one thread. (ParallelMode.None gives them neither.)
[assembly: CollectionBehavior(CollectionBehavior.CollectionPerAssembly)]
[assembly: Parallelization(Mode = ParallelMode.Collections, Algorithm = ParallelAlgorithm.Aggressive, MaxThreads = 1)]
