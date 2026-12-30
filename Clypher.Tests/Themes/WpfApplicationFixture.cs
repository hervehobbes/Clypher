using System.Windows;
using System.Windows.Threading;

namespace Clypher.Tests.Themes;

/// <summary>
/// Fournit une <see cref="Application"/> WPF vivante sur un thread STA dédié, partagée par
/// les tests de thème.
///
/// Pourquoi c'est nécessaire : les palettes se chargent par URI « pack:// », et le schéma
/// pack n'est enregistré auprès de <see cref="System.Net.WebRequest"/> que par
/// l'initialisation d'<see cref="Application"/>. Sans elle,
/// <c>ResourceDictionary.Source</c> lève « The URI prefix is not recognized ».
///
/// Une seule <see cref="Application"/> peut exister par AppDomain : d'où la fixture de
/// collection (cf. <see cref="WpfApplicationCollection"/>), qui sérialise les tests de
/// thème au lieu de les laisser paralléliser.
/// </summary>
public sealed class WpfApplicationFixture : IDisposable
{
    private readonly Thread _thread;
    private Dispatcher? _dispatcher;

    public WpfApplicationFixture()
    {
        var pret = new ManualResetEventSlim();

        _thread = new Thread(() =>
        {
            _dispatcher = Dispatcher.CurrentDispatcher;

            // L'instance suffit : son initialisation enregistre le schéma pack. On ne
            // lance pas Run() — la boucle de messages du Dispatcher suffit aux tests.
            if (Application.Current is null)
            {
                _ = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            }

            pret.Set();
            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "clypher-tests-wpf",
        };

        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        pret.Wait();
    }

    /// <summary>Exécute <paramref name="action"/> sur le thread STA et renvoie son résultat.</summary>
    public T Invoke<T>(Func<T> action)
        => _dispatcher!.Invoke(action);

    public void Dispose()
        => _dispatcher?.InvokeShutdown();
}

[CollectionDefinition(Name)]
public sealed class WpfApplicationCollection : ICollectionFixture<WpfApplicationFixture>
{
    public const string Name = "wpf-application";
}
