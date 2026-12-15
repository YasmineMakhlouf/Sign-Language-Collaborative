// Lets the editor parity tests call the recognizers' per-frame check (CheckFrame), exactly like the package's
// own csharp_tests/ParityRunner.cs does. The recognizer files themselves are byte-identical to the deployment
// packages (MD5 in each folder's MANIFEST.json) and must not be edited.
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("SawtakBeidak.Recognition.Tests")]
