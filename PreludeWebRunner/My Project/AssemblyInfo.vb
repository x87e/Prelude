' =====================================================================
'  AssemblyInfo.vb
'  Metadata baked into the compiled .exe (shown in File > Properties).
' =====================================================================

Imports System.Reflection
Imports System.Runtime.InteropServices
Imports System.Windows

' --- Descriptive information ---
<Assembly: AssemblyTitle("Prelude WebRunner")>
<Assembly: AssemblyDescription("Run local language models with web access on Windows using CPU.")>
<Assembly: AssemblyProduct("Prelude Local Model Runner")>
<Assembly: AssemblyCopyright("Copyright © Dan Boski 2026")>

' --- Not exposed to COM ---
<Assembly: ComVisible(False)>

' --- Tells WPF where to look for theme-specific and generic resource dictionaries ---
'     None             = no per-OS-theme dictionaries in this app
'     SourceAssembly   = generic dictionary (if ever added) lives in this assembly
<Assembly: ThemeInfo(ResourceDictionaryLocation.None, ResourceDictionaryLocation.SourceAssembly)>

' --- Version numbers (Major.Minor.Build.Revision) ---
<Assembly: AssemblyVersion("0.1.0.0")>
<Assembly: AssemblyFileVersion("0.1.0.0")>
