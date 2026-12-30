using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Clypher.Helpers;

/// <summary>
/// Attached property pour restreindre un TextBox aux entiers positifs uniquement.
/// Accepte uniquement les chiffres (0-9), rejette virgule, point, signes et tout autre caractère.
/// </summary>
public static class PositiveIntegerValidation
{
    public static bool GetIsEnabled(DependencyObject obj)
        => (bool)obj.GetValue(IsEnabledProperty);

    public static void SetIsEnabled(DependencyObject obj, bool value)
        => obj.SetValue(IsEnabledProperty, value);

    public static readonly DependencyProperty IsEnabledProperty =
        DependencyProperty.RegisterAttached(
            "IsEnabled",
            typeof(bool),
            typeof(PositiveIntegerValidation),
            new PropertyMetadata(false, OnIsEnabledChanged));

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBox textBox)
            return;

        if ((bool)e.NewValue)
        {
            textBox.PreviewTextInput += OnPreviewTextInput;
            DataObject.AddPastingHandler(textBox, OnPaste);
        }
        else
        {
            textBox.PreviewTextInput -= OnPreviewTextInput;
            DataObject.RemovePastingHandler(textBox, OnPaste);
        }
    }

    private static void OnPreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        // N'accepter que les chiffres (0-9)
        e.Handled = !IsTextValid(e.Text);
    }

    private static void OnPaste(object sender, DataObjectPastingEventArgs e)
    {
        if (e.DataObject.GetDataPresent(DataFormats.Text))
        {
            var text = e.DataObject.GetData(DataFormats.Text) as string;
            if (!IsTextValid(text))
            {
                e.CancelCommand(); // Bloquer le collage
            }
        }
        else
        {
            e.CancelCommand();
        }
    }

    /// <summary>
    /// Vérifie que le texte ne contient que des chiffres.
    /// </summary>
    public static bool IsValidText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return true; // Vide est autorisé (pour la suppression)

        return text.All(char.IsDigit);
    }

    private static bool IsTextValid(string? text) => IsValidText(text);
}
