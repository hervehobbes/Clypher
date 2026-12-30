using System.Resources;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows;

[assembly: InternalsVisibleTo("Clypher.Tests")]

// Toutes les DLL natives appelées (user32, kernel32, shcore, dwmapi) sont des DLL système :
// résolues dans System32 seulement, aucun détournement par le répertoire de l'exe ou le PATH (CA5392).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

// Culture neutre = anglais, embarqué dans l'exe : toute langue sans satellite
// retombe dessus (modèle hub-and-spoke, cf. ARCHITECTURE.md, « Localization »).
[assembly: NeutralResourcesLanguage("en")]

[assembly: ThemeInfo(
    ResourceDictionaryLocation.None,            //where theme specific resource dictionaries are located
                                                //(used if a resource is not found in the page,
                                                // or application resource dictionaries)
    ResourceDictionaryLocation.SourceAssembly   //where the generic resource dictionary is located
                                                //(used if a resource is not found in the page,
                                                // app, or any theme specific resource dictionaries)
)]
