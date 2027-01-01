#if UNITY_EDITOR
using System.Runtime.CompilerServices;

// The adjacent asmref puts this attribute in SpaceAI2 only in the development project.
[assembly: InternalsVisibleTo("SpaceAI2.Tests")]
#endif
