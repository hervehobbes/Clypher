using System.Windows.Controls;
using System.Windows.Input;

namespace Clypher.Views;

/// <summary>Contenu de l'aide des raccourcis clavier (F1) : titre et liste des
/// raccourcis, colonne « raccourci » alignée sur les 4 sections par taille
/// partagée (Grid.IsSharedSizeScope dans le XAML).</summary>
public partial class ShortcutsHelpView : UserControl
{
    public ShortcutsHelpView()
    {
        InitializeComponent();
    }

    /// <summary>Fait défiler la liste des raccourcis au clavier : ↑/↓ d'une ligne,
    /// Page↑/Page↓ d'une page, Début/Fin aux extrémités. Sans effet pour une autre touche.</summary>
    public void ScrollByKey(Key key)
    {
        switch (key)
        {
            case Key.Up: HelpScroll.LineUp(); break;
            case Key.Down: HelpScroll.LineDown(); break;
            case Key.PageUp: HelpScroll.PageUp(); break;
            case Key.PageDown: HelpScroll.PageDown(); break;
            case Key.Home: HelpScroll.ScrollToHome(); break;
            case Key.End: HelpScroll.ScrollToEnd(); break;
        }
    }
}
