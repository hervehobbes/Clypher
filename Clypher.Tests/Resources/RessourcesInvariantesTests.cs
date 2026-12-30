using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xunit.Abstractions;

namespace Clypher.Tests.Resources;

// Test de garde : parse les .resx et les .xaml sources (pas l'assembly compilée),
// donc aucun effet si les fichiers de production sont modifiés ailleurs — un changement
// qui casse une invariante casse ce test, pas l'inverse.
public partial class RessourcesInvariantesTests
{
    private static readonly string RacineDepot = TrouverRacineDepot();
    private static readonly string DossierClypher = Path.Combine(RacineDepot, "Clypher");
    private static readonly string DossierViews = Path.Combine(DossierClypher, "Views");

    // Le fichier sans code de culture est la langue neutre : « en », langue de
    // secours déclarée par NeutralResourcesLanguage ; chaque Strings.<code>.resx
    // est une langue supplémentaire.
    private static readonly List<LangueResx> Langues = DecouvrirLangues();

    [GeneratedRegex(@"Strings\.([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ReferenceStrings { get; }

    [GeneratedRegex(@"res:Strings\.([A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex ReferenceResStrings { get; }

    [GeneratedRegex(@"^\{StaticResource\s+(\S+)\s*\}$")]
    private static partial Regex ReferenceStaticResource { get; }

    private static readonly XNamespace NsPresentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace NsX = "http://schemas.microsoft.com/winfx/2006/xaml";

    // Attributs dont la valeur est affichée à l'utilisateur : un littéral y est
    // un manquement i18n, la valeur doit venir de {x:Static res:Strings.…}.
    // ToolTipText est l'infobulle Hardcodet du TaskbarIcon (App.xaml).
    private static readonly string[] AttributsAffichage = ["Text", "Content", "Header", "ToolTip", "ToolTipText", "Title", "Watermark"];

    // Nom du produit : seule exception littérale nommée — il contient
    // des lettres mais n'est pas traduisible ; pas de motif générique, pas de liste.
    private const string NomDuProduit = "Clypher";

    // Segoe MDL2 Assets et Segoe Fluent Icons : même zone d'usage privée, même
    // exclusion — QuickSearchWindow et EntryMetadataFooter portent leurs glyphes sur la
    // seconde, sinon les glyphes existants de ces deux fichiers seraient signalés à tort.
    private static readonly HashSet<string> PolicesIcones = new(StringComparer.Ordinal)
    {
        "Segoe MDL2 Assets",
        "Segoe Fluent Icons",
    };

    private readonly ITestOutputHelper _sortie;

    public RessourcesInvariantesTests(ITestOutputHelper sortie) => _sortie = sortie;

    private static string TrouverRacineDepot()
    {
        var depart = AppContext.BaseDirectory;
        var dossier = new DirectoryInfo(depart);
        while (dossier is not null)
        {
            if (File.Exists(Path.Combine(dossier.FullName, "Clypher.slnx")))
                return dossier.FullName;
            dossier = dossier.Parent;
        }

        Assert.Fail($"Racine du dépôt (Clypher.slnx) introuvable en remontant depuis {depart}");
        return string.Empty;
    }

    private sealed record EntreeResx(string Cle, string Valeur);

    private static List<EntreeResx> LireResx(string chemin) =>
        XDocument.Load(chemin).Root!.Elements("data")
            .Select(e => new EntreeResx(e.Attribute("name")!.Value, e.Element("value")?.Value ?? string.Empty))
            .ToList();

    private sealed record LangueResx(string Code, string Chemin);

    private static List<LangueResx> DecouvrirLangues()
    {
        var dossier = Path.Combine(DossierClypher, "Resources");
        var langues = Directory.EnumerateFiles(dossier, "Strings*.resx")
            .Select(chemin =>
            {
                var nom = Path.GetFileNameWithoutExtension(chemin);
                return new LangueResx(nom == "Strings" ? "en" : nom["Strings.".Length..], chemin);
            })
            .OrderBy(l => l.Code != "en")
            .ThenBy(l => l.Code, StringComparer.Ordinal)
            .ToList();
        Assert.True(langues.Any(l => l.Code == "en"), $"Strings.resx introuvable dans {dossier}");
        return langues;
    }

    private static string CheminResx(string langue) =>
        Langues.Single(l => l.Code == langue).Chemin;

    // Codes des langues découvertes : cas des théories multi-langues.
    public static TheoryData<string> CodesLangues()
    {
        var donnees = new TheoryData<string>();
        foreach (var langue in Langues)
            donnees.Add(langue.Code);
        return donnees;
    }

    private static IEnumerable<string> FichiersSource(string motif) =>
        Directory.EnumerateFiles(DossierClypher, motif, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));

    // Première occurrence de `_` suivi d'un caractère alphanumérique ; `__` est un
    // underscore littéral en WPF (à ignorer, jamais une touche d'accès).
    private static char? ExtraireToucheAcces(string valeur)
    {
        for (var i = 0; i < valeur.Length - 1; i++)
        {
            if (valeur[i] != '_') continue;
            if (valeur[i + 1] == '_')
            {
                i++;
                continue;
            }

            if (char.IsLetterOrDigit(valeur[i + 1]))
                return char.ToUpperInvariant(valeur[i + 1]);
        }

        return null;
    }

    // Parité strictement en↔fr : décision assumée, pas un oubli. Une langue
    // supplémentaire peut être incomplète, la clé absente retombant sur l'anglais.
    [Fact]
    public void Cles_SontEnPariteStricteEntreEnEtFr()
    {
        Assert.True(Langues.Any(l => l.Code == "fr"),
            "Strings.fr.resx introuvable : la parité stricte en↔fr n'est plus vérifiable");

        var clesEn = LireResx(CheminResx("en")).Select(e => e.Cle).ToHashSet();
        var clesFr = LireResx(CheminResx("fr")).Select(e => e.Cle).ToHashSet();
        var manquantesEnFr = clesEn.Except(clesFr).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var manquantesEnNeutre = clesFr.Except(clesEn).OrderBy(c => c, StringComparer.Ordinal).ToList();

        var message = new StringBuilder();
        if (manquantesEnFr.Count > 0) message.AppendLine($"Absentes de Strings.fr.resx : {string.Join(", ", manquantesEnFr)}");
        if (manquantesEnNeutre.Count > 0) message.AppendLine($"Absentes de Strings.resx : {string.Join(", ", manquantesEnNeutre)}");

        Assert.True(message.Length == 0, message.ToString());
    }

    [Fact]
    public void Cles_NAucunDoublonDansChaqueLangue()
    {
        var message = new StringBuilder();
        foreach (var langue in Langues)
        {
            var doublons = LireResx(langue.Chemin)
                .GroupBy(e => e.Cle)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .OrderBy(c => c, StringComparer.Ordinal)
                .ToList();
            if (doublons.Count > 0)
                message.AppendLine($"Doublons dans {Path.GetFileName(langue.Chemin)} : {string.Join(", ", doublons)}");
        }

        Assert.True(message.Length == 0, message.ToString());
    }

    [Fact]
    public void Cles_NAucuneOrpheline()
    {
        var neutre = LireResx(CheminResx("en"));

        var refXaml = new HashSet<string>();
        foreach (var fichier in FichiersSource("*.xaml"))
            foreach (Match m in ReferenceStrings.Matches(File.ReadAllText(fichier)))
                refXaml.Add(m.Groups[1].Value);

        var refCs = new HashSet<string>();
        foreach (var fichier in FichiersSource("*.cs"))
            foreach (Match m in ReferenceStrings.Matches(File.ReadAllText(fichier)))
                refCs.Add(m.Groups[1].Value);

        var referencees = new HashSet<string>(refXaml);
        referencees.UnionWith(refCs);

        var clesResx = neutre.Select(e => e.Cle).ToList();
        var orphelines = clesResx.Where(c => !referencees.Contains(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();
        var uniquementCs = clesResx.Where(c => refCs.Contains(c) && !refXaml.Contains(c)).OrderBy(c => c, StringComparer.Ordinal).ToList();

        _sortie.WriteLine($"{clesResx.Count} clés balayées ; {uniquementCs.Count} trouvées uniquement côté C# : {string.Join(", ", uniquementCs)}");

        Assert.True(orphelines.Count == 0, $"Clés orphelines : {string.Join(", ", orphelines)}");
    }

    private static HashSet<string> ExtraireClesXaml(string xaml) =>
        ReferenceResStrings.Matches(xaml).Select(m => m.Groups[1].Value).ToHashSet();

    private static string TrouverTypeVueInjectee(string codeBehind, string nomOnglet)
    {
        var motifNew = new Regex($@"{Regex.Escape(nomOnglet)}\.Content\s*=\s*new\s+(\w+)");
        var m = motifNew.Match(codeBehind);
        if (m.Success) return m.Groups[1].Value;

        var motifVariable = new Regex($@"{Regex.Escape(nomOnglet)}\.Content\s*=\s*(\w+)\s*;");
        var mv = motifVariable.Match(codeBehind);
        if (!mv.Success)
            throw new InvalidOperationException($"Onglet {nomOnglet} : injection introuvable dans SettingsWindow.xaml.cs");

        var identifiant = mv.Groups[1].Value;
        var motifType = new Regex($@"(\w+)\s+{Regex.Escape(identifiant)}\s*[,)]");
        var mt = motifType.Match(codeBehind);
        if (!mt.Success)
            throw new InvalidOperationException($"Type du paramètre {identifiant} introuvable dans SettingsWindow.xaml.cs");

        return mt.Groups[1].Value;
    }

    private sealed record Portee(string Nom, HashSet<string> Cles);

    // Une portée par fichier de Views/*.xaml, sauf SettingsWindow.xaml qui éclate en
    // une portée par onglet : inline (contenu direct) ou vue injectée (résolue depuis
    // le code-behind). Toute clé de SettingsWindow.xaml qui n'appartient au contenu
    // d'aucun onglet — titre de fenêtre, en-tête de chaque TabItem (visible dans la
    // barre quel que soit l'onglet actif), boutons Annuler/Enregistrer — est visible
    // depuis n'importe quel onglet sélectionné : elle s'ajoute donc à chacune des dix
    // portées d'onglet, au même titre que le contenu propre de l'onglet.
    private static List<Portee> ConstruirePortees()
    {
        var fichiersVues = Directory.EnumerateFiles(DossierViews, "*.xaml")
            .Where(f => Path.GetFileName(f) != "SettingsWindow.xaml")
            .ToList();

        var clesParFichier = fichiersVues.ToDictionary(
            f => Path.GetFileName(f)!,
            f => ExtraireClesXaml(File.ReadAllText(f)));

        var settingsXaml = File.ReadAllText(Path.Combine(DossierViews, "SettingsWindow.xaml"));
        var settingsCs = File.ReadAllText(Path.Combine(DossierViews, "SettingsWindow.xaml.cs"));
        var doc = XDocument.Parse(settingsXaml);
        var tousLesTabItems = doc.Descendants(NsPresentation + "TabItem").ToList();

        var clesContenuOnglets = tousLesTabItems
            .SelectMany(t => t.Elements())
            .Select(e => e.ToString())
            .SelectMany(ExtraireClesXaml)
            .ToHashSet();
        var clesHorsOnglet = ExtraireClesXaml(settingsXaml).Except(clesContenuOnglets).ToHashSet();

        var portees = new List<Portee>();
        var fichiersOngletsInjectes = new HashSet<string>();
        var compteurInline = 0;

        foreach (var tabItem in tousLesTabItems)
        {
            var nomAttr = tabItem.Attribute(NsX + "Name")?.Value;
            var aDuContenu = tabItem.Elements().Any();

            if (nomAttr is not null && !aDuContenu)
            {
                var typeVue = TrouverTypeVueInjectee(settingsCs, nomAttr);
                fichiersOngletsInjectes.Add($"{typeVue}.xaml");
            }
            else
            {
                var cles = new HashSet<string>(clesHorsOnglet);
                cles.UnionWith(tabItem.Elements().Select(e => e.ToString()).SelectMany(ExtraireClesXaml));
                portees.Add(new Portee($"SettingsWindow.xaml#onglet{compteurInline}({nomAttr ?? "inline"})", cles));
                compteurInline++;
            }
        }

        foreach (var (fichier, cles) in clesParFichier)
        {
            var ensemble = new HashSet<string>(cles);
            if (fichiersOngletsInjectes.Contains(fichier))
                ensemble.UnionWith(clesHorsOnglet);
            portees.Add(new Portee(fichier, ensemble));
        }

        return portees;
    }

    [Theory]
    [MemberData(nameof(CodesLangues))]
    public void ToucheAcces_EstUniqueParPortee(string langue)
    {
        var valeurs = LireResx(CheminResx(langue))
            .ToDictionary(e => e.Cle, e => e.Valeur);

        var portees = ConstruirePortees();
        _sortie.WriteLine($"[{langue}] {portees.Count} portées construites.");
        foreach (var portee in portees.OrderBy(p => p.Nom, StringComparer.Ordinal))
            _sortie.WriteLine($"  {portee.Nom} : {portee.Cles.Count} clés");
        foreach (var portee in portees.Take(3))
            _sortie.WriteLine($"  DETAIL {portee.Nom} ({portee.Cles.Count} clés) : {string.Join(", ", portee.Cles.OrderBy(c => c, StringComparer.Ordinal))}");

        var messages = new List<string>();
        foreach (var portee in portees)
        {
            var parLettre = new Dictionary<char, List<string>>();
            foreach (var cle in portee.Cles)
            {
                if (!valeurs.TryGetValue(cle, out var valeur)) continue;
                var lettre = ExtraireToucheAcces(valeur);
                if (lettre is null) continue;

                if (!parLettre.TryGetValue(lettre.Value, out var liste))
                    parLettre[lettre.Value] = liste = [];
                liste.Add(cle);
            }

            foreach (var (lettre, cles) in parLettre.Where(kv => kv.Value.Count > 1))
                messages.Add($"Portée {portee.Nom}, touche '{lettre}' : {string.Join(", ", cles)}");
        }

        Assert.True(messages.Count == 0, string.Join(Environment.NewLine, messages));
    }

    [Theory]
    [MemberData(nameof(CodesLangues))]
    public void PrefixeCommun_NePorteJamaisDeToucheAcces(string langue)
    {
        var entrees = LireResx(CheminResx(langue));
        var violations = entrees
            .Where(e => e.Cle.StartsWith("Common_", StringComparison.Ordinal))
            .Where(e => ExtraireToucheAcces(e.Valeur) is not null)
            .Select(e => e.Cle)
            .ToList();

        Assert.True(violations.Count == 0, $"Touche d'accès trouvée sur une clé Common_ : {string.Join(", ", violations)}");
    }

    [Theory]
    [MemberData(nameof(CodesLangues))]
    public void Valeurs_NeContiennentAucunCaractereDeLaZoneUsagePrive(string langue)
    {
        var entrees = LireResx(CheminResx(langue));
        var violations = entrees
            .Where(e => e.Valeur.Any(c => c >= (char)0xE000 && c <= (char)0xF8FF))
            .Select(e => e.Cle)
            .ToList();

        Assert.True(violations.Count == 0, $"Caractère de la zone d'usage privé (U+E000–U+F8FF) trouvé sur : {string.Join(", ", violations)}");
    }

    private static bool EstZoneUsagePrivee(char c) => c is >= '\uE000' and <= '\uF8FF';

    // Un glyphe d'icône est légitime dès que l'élément porte une police d'icônes,
    // sous l'une des trois formes du dépôt : attribut FontFamily sur l'élément ou
    // un ancêtre (la propriété hérite), style inline en propriété-élément
    // (ex. Button.Style du bouton Paramètres de QuickSearchWindow), ou style
    // référencé {StaticResource …} résolu dans l'index des styles.
    // Un Setter sous Style.Triggers écrit la propriété de l'élément stylé : pour
    // lui, le Style englobant est un ancêtre.
    private static bool PortePoliceIcones(XElement element, Dictionary<string, XElement> stylesParCle)
    {
        foreach (var e in element.AncestorsAndSelf())
        {
            if (PolicesIcones.Contains((e.Attribute("FontFamily")?.Value ?? string.Empty).Trim())) return true;

            if (e.Name.LocalName == "Style" && StylePortePoliceIcones(e, stylesParCle, [])) return true;

            foreach (var wrapper in e.Elements().Where(c => c.Name.LocalName == "Style" || c.Name.LocalName.EndsWith(".Style", StringComparison.Ordinal)))
            {
                // <Button.Style> enveloppe <Style> : les Setters vivent sur l'élément interne.
                var styleInline = wrapper.Name.LocalName == "Style" ? wrapper : wrapper.Element(NsPresentation + "Style");
                if (styleInline is not null && StylePortePoliceIcones(styleInline, stylesParCle, [])) return true;
            }

            var reference = ReferenceStaticResource.Match(e.Attribute("Style")?.Value ?? string.Empty);
            if (reference.Success && stylesParCle.TryGetValue(reference.Groups[1].Value, out var style)
                && StylePortePoliceIcones(style, stylesParCle, [reference.Groups[1].Value])) return true;
        }

        return false;
    }

    private static bool StylePortePoliceIcones(XElement style, Dictionary<string, XElement> stylesParCle, HashSet<string> visites)
    {
        var policeDirecte = style.Elements(NsPresentation + "Setter")
            .Any(s => s.Attribute("Property")?.Value?.Split('.').Last() == "FontFamily"
                   && PolicesIcones.Contains((s.Attribute("Value")?.Value ?? string.Empty).Trim()));
        if (policeDirecte) return true;

        // BasedOn vers un style à clé ({StaticResource {x:Type …}} ne se résout pas
        // statiquement : ignoré, aucun style implicite ne pose une police d'icônes
        // dans ce dépôt).
        var basedOn = ReferenceStaticResource.Match(style.Attribute("BasedOn")?.Value ?? string.Empty);
        return basedOn.Success
            && stylesParCle.TryGetValue(basedOn.Groups[1].Value, out var parent)
            && visites.Add(basedOn.Groups[1].Value)
            && StylePortePoliceIcones(parent, stylesParCle, visites);
    }

    // Retourne le motif d'exclusion de la valeur, ou null si c'est un littéral
    // affichable à signaler. Critère unique des symboles (une liste de signes
    // laissait passer ✕ et les emojis) : une valeur sans aucune lettre Unicode
    // n'est pas traduisible — c'est une icône ou un symbole, jamais un libellé.
    private static string? MotifExclusion(XElement element, string valeur, Dictionary<string, XElement> stylesParCle)
    {
        if (string.IsNullOrWhiteSpace(valeur)) return "vide";
        if (valeur.StartsWith('{')) return "markup extension";
        if (valeur == NomDuProduit) return "nom du produit";
        var reduite = valeur.Trim();
        if (reduite.All(EstZoneUsagePrivee) && PortePoliceIcones(element, stylesParCle))
            return "glyphe d'icône (U+E000–U+F8FF sur police d'icônes)";
        if (!reduite.Any(char.IsLetter)) return "sans lettre Unicode (icône ou symbole)";
        return null;
    }

    // Sixième invariante : aucun littéral affichable ne doit rester en XAML — elle
    // balaie tous les fichiers alors que la parité/les orphelines sont aveugles aux
    // littéraux (App.xaml a porté un Header="Paramètres").
    [Fact]
    public void Xaml_NeContientAucunLitteralAffichable()
    {
        var inspectes = 0;
        var exclusions = new Dictionary<string, int>();
        var litteraux = new List<LitteralXaml>();

        // Première passe : charger tous les .xaml et indexer les styles à clé pour
        // résoudre les références {StaticResource …} : un style à clé peut vivre dans
        // le .xaml d'une vue, pas seulement dans un dictionnaire partagé.
        var documents = FichiersSource("*.xaml").OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => (Chemin: Path.GetRelativePath(RacineDepot, f), Doc: XDocument.Load(f, LoadOptions.SetLineInfo)))
            .ToList();
        var stylesParCle = documents
            .SelectMany(d => d.Doc.Descendants(NsPresentation + "Style"))
            .Select(s => (Cle: s.Attribute(NsX + "Key")?.Value, Style: s))
            .Where(kv => kv.Cle is not null)
            .ToDictionary(kv => kv.Cle!, kv => kv.Style);

        foreach (var (cheminRelatif, doc) in documents)
        {
            foreach (var element in doc.Descendants())
            {
                foreach (var attribut in element.Attributes()
                             .Where(a => a.Name.Namespace == XNamespace.None
                                      && AttributsAffichage.Contains(a.Name.LocalName)))
                {
                    inspectes++;
                    Enregistrer(element, attribut.Name.LocalName, attribut.Value, ((IXmlLineInfo)attribut).LineNumber, cheminRelatif, stylesParCle, litteraux, exclusions);
                }

                // <Setter Property="Content" Value="…"/> sous Style.Triggers : la
                // valeur affichée vit sur l'attribut Value, aucun attribut
                // d'affichage ne la porte — un grep sur les seuls attributs d'affichage
                // la rate (flèches de tri, chevrons de la barre de filtres).
                if (element.Name.LocalName != "Setter") continue;
                var propriete = element.Attribute("Property")?.Value;
                if (propriete is null || !AttributsAffichage.Contains(propriete.Split('.').Last())) continue;
                var valeurSetter = element.Attribute("Value")?.Value;
                if (valeurSetter is null) continue;
                inspectes++;
                Enregistrer(element, $"Setter {propriete}", valeurSetter, ((IXmlLineInfo)element).LineNumber, cheminRelatif, stylesParCle, litteraux, exclusions);
            }
        }

        _sortie.WriteLine($"{inspectes} attributs d'affichage inspectés dans les .xaml de Clypher/.");
        foreach (var (motif, nombre) in exclusions.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            _sortie.WriteLine($"  {nombre} exclus au motif « {motif} »");
        _sortie.WriteLine($"{litteraux.Count} littéraux affichables signalés.");

        Assert.True(litteraux.Count == 0,
            "Littéraux affichables en XAML hors ressources :" + Environment.NewLine
            + string.Join(Environment.NewLine, litteraux));
    }

    private static void Enregistrer(
        XElement element,
        string attribut,
        string valeur,
        int ligne,
        string cheminRelatif,
        Dictionary<string, XElement> stylesParCle,
        List<LitteralXaml> litteraux,
        Dictionary<string, int> exclusions)
    {
        var motif = MotifExclusion(element, valeur, stylesParCle);
        if (motif is null)
            litteraux.Add(new LitteralXaml(cheminRelatif, ligne, attribut, valeur));
        else
            exclusions[motif] = exclusions.GetValueOrDefault(motif) + 1;
    }

    private sealed record LitteralXaml(string Fichier, int Ligne, string Attribut, string Valeur)
    {
        public override string ToString() => $"{Fichier}:{Ligne} {Attribut}=\"{Valeur}\"";
    }
}
