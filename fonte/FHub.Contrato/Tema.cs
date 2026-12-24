using System.Windows;
using System.Windows.Media;

namespace FHub;

/// <summary>Tokens de cor da casa (iguais ao base.css do protótipo). As peças usam SetResourceReference: trocar o tema muda tudo na hora.
/// "P" e "PEscuro" = cor do programa aberto (o hub põe no recurso da página).</summary>
public static class Tema
{
    public static readonly Dictionary<string, string> Escuro = new()
    {
        ["Fundo"] = "#16161A", ["FundoFundo"] = "#101013", ["Linha"] = "#2C2C33", ["LinhaForte"] = "#3A3A42",
        ["Texto"] = "#E9E6DF", ["Texto2"] = "#9A978F", ["Apagado"] = "#6F6D68",
        ["Acento"] = "#FF5A1F", ["AcentoEscuro"] = "#3A1C12", ["SobreAcento"] = "#16161A",
        ["Foco"] = "#8E8B93", ["SobreBorda"] = "#4A4952",
        ["C1"] = "#1D1D22", ["B1"] = "#2F2F37", ["B1Sobre"] = "#4A4A54",
        ["C2"] = "#25252C", ["B2"] = "#3D3D47",
        ["Sup"] = "#2C2C34", ["SupSobre"] = "#3A3A43", ["SupBorda"] = "#4C4C57",
        ["Painel"] = "#1B1B20", ["PainelBorda"] = "#26262D",
        ["Verde"] = "#57C27A", ["Azul"] = "#5AA9FF", ["Erro"] = "#FF5A5A", ["Alerta"] = "#E8C15A",
        ["AvisoFundo"] = "#2A2416", ["AvisoBorda"] = "#4A3F20", ["OkFundo"] = "#16281D", ["OkBorda"] = "#2C5A3A",
        ["Monitor"] = "#0D0D10", ["Fechar"] = "#C42B1C", ["Transparente"] = "#00000000", ["TrilhoSobre"] = "#141417",
    };
    public static readonly Dictionary<string, string> Claro = new(Escuro)
    {
        ["Fundo"] = "#F3F3F1", ["FundoFundo"] = "#E4E4E0", ["Linha"] = "#DCDCD7", ["LinhaForte"] = "#C9C9C3",
        ["Texto"] = "#1D1D20", ["Texto2"] = "#5F5E5A", ["Apagado"] = "#8C8A85",
        ["C1"] = "#FFFFFF", ["B1"] = "#E1E1DC", ["B1Sobre"] = "#BDBDB6",
        ["C2"] = "#F7F7F5", ["B2"] = "#D6D6D0",
        ["Sup"] = "#FFFFFF", ["SupSobre"] = "#EEEEEA", ["SupBorda"] = "#C9C9C3",
        ["Painel"] = "#FFFFFF", ["PainelBorda"] = "#E3E3DE",
        ["Foco"] = "#6F6D68", ["SobreBorda"] = "#B5B5AE", ["TrilhoSobre"] = "#EEEEEB",
        ["AvisoFundo"] = "#FBF3DC", ["AvisoBorda"] = "#E8D49A",
    };

    public static bool EhClaro { get; private set; }
    public static event Action? Mudou;

    public static SolidColorBrush Pincel(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    /// <summary>Aplica o tema nos recursos do aplicativo (chame uma vez no início e ao trocar).</summary>
    public static void Aplicar(ResourceDictionary r, bool claro)
    {
        EhClaro = claro;
        foreach (var (k, v) in claro ? Claro : Escuro) r[k] = Pincel(v);
        if (!r.Contains("P")) { r["P"] = Pincel(Escuro["Acento"]); r["PEscuro"] = Pincel(Escuro["AcentoEscuro"]); }
        if (!r.Contains("FHubRolagem")) { r["FHubRolagem"] = true; r.MergedDictionaries.Add((ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Rolagem)); }
        Mudou?.Invoke();
    }

    /// <summary>Põe a cor do programa num elemento (vale para tudo dentro dele).</summary>
    public static void CorDoPrograma(FrameworkElement e, string cor, string escura)
    {
        e.Resources["P"] = Pincel(cor);
        e.Resources["PEscuro"] = Pincel(EhClaro ? Misturar(cor, "#FFFFFF", .86) : escura);
    }

    public static string Misturar(string a, string b, double t)
    {
        var x = (Color)ColorConverter.ConvertFromString(a); var y = (Color)ColorConverter.ConvertFromString(b);
        byte m(byte p, byte q) => (byte)Math.Round(p + (q - p) * t);
        return $"#{m(x.R, y.R):X2}{m(x.G, y.G):X2}{m(x.B, y.B):X2}";
    }

    /// <summary>Barra de rolagem fina da casa (8 px, polegar B2 arredondado, sem setas).</summary>
    const string Rolagem = """
        <ResourceDictionary xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
          <Style TargetType="ScrollBar">
            <Setter Property="Width" Value="8"/><Setter Property="MinWidth" Value="8"/><Setter Property="Margin" Value="0,2,3,6"/>
            <Setter Property="Template"><Setter.Value><ControlTemplate TargetType="ScrollBar">
              <Track x:Name="PART_Track" IsDirectionReversed="True">
                <Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType="Thumb"><Border CornerRadius="4" Background="{DynamicResource B2}"/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
              </Track>
            </ControlTemplate></Setter.Value></Setter>
          </Style>
        </ResourceDictionary>
        """;

    public static readonly FontFamily Fonte = new("Segoe UI Variable Text, Segoe UI");
    public static readonly FontFamily FonteTitulo = new("Segoe UI Variable Display, Segoe UI Variable Text, Segoe UI");
}
