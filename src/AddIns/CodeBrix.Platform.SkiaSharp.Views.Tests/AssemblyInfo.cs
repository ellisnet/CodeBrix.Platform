using Xunit.Sdk;
using Xunit.v3;

// This suite runs one test at a time, on purpose.
//
// One thing it exercises is process-wide, not per-canvas: the fake IDisplayInformationExtension this
// suite registers with the platform's extensibility registry (one registration for the whole process,
// and DisplayInformation caches one instance per window id). A test that changes the scale and
// restores it in a finally is only safe if nothing else is running meanwhile.
//
// xUnit.net v3 4.0 made CollectionBehaviorAttribute.DisableTestParallelization obsolete-as-error;
// Xunit.v3.ParallelizationAttribute is its replacement, and ParallelMode.None is "do not run tests
// side by side". The named collection in this suite (DisplayScaleCollection) stays as well: it says
// WHICH switch a class touches, and it keeps the guarantee if this attribute is ever relaxed.
[assembly: Parallelization(Mode = ParallelMode.None)]
