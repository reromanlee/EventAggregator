#if UNITY_EDITOR || UNITY_INCLUDE_TESTS
using System.Runtime.CompilerServices;

// Exposes internal debugger, thread, and subscription helpers to editor and test assemblies only.
// Compiled out of shipping player builds without tests.
#if UNITY_EDITOR
[assembly: InternalsVisibleTo("reromanlee.EventAggregator.Editor")]
[assembly: InternalsVisibleTo("reromanlee.EventAggregator.Tests.Editor")]
#endif
[assembly: InternalsVisibleTo("reromanlee.EventAggregator.Tests.Runtime")]
#endif
