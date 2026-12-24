using System.Windows;

namespace FHub;

/// <summary>Versão do contrato. Programa feito para outra versão não carrega (aparece em vermelho em Programas).</summary>
public static class Versao
{
    public const int Contrato = 1;
    public const string Hub = "1.0.0";
}

/// <summary>Marca o .dll como programa do FHub e aponta a classe que implementa <see cref="IPrograma"/>.</summary>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class ProgramaFHubAttribute(Type classe, int contrato) : Attribute
{
    public Type Classe { get; } = classe;
    public int Contrato { get; } = contrato;
}

/// <summary>Estado mostrado no trilho, na bandeja e em Programas.</summary>
public enum TipoEstado { Neutro, Ok, Aviso, Erro }
public readonly record struct Estado(TipoEstado Tipo, string Texto);

/// <summary>Item do menu da bandeja. Marcado = check à esquerda.</summary>
public sealed record ItemBandeja(string Texto, Action Acao, bool Marcado = false);

/// <summary>Ação que pode ganhar atalho global. Padrao = tecla sugerida ("Ctrl+Alt+L") ou vazio.</summary>
public sealed record AcaoAtalho(string Id, string Nome, Action Acao, string Padrao = "");

/// <summary>Um cartão na grade de 12 linhas à direita do palco.</summary>
public sealed record Celula(UIElement Cartao, int Coluna, int Linha, int Linhas);

/// <summary>A aba do programa: palco à esquerda (largura em px de projeto, 0 = sem palco) e cartões à direita.</summary>
public sealed class Pagina
{
    public UIElement? Palco { get; init; }
    public double LarguraPalco { get; init; } = 400;
    /// <summary>Larguras relativas das colunas da grade (ex.: 1, 1).</summary>
    public double[] Colunas { get; init; } = [1, 1];
    public List<Celula> Celulas { get; } = [];
    /// <summary>Cortina opcional por cima da página inteira (o programa liga/desliga pela Visibility dela).</summary>
    public UIElement? Cortina { get; init; }
}

/// <summary>O que o hub oferece ao programa.</summary>
public interface IHub
{
    /// <summary>Pasta de dados só deste programa (config, agenda...). Já existe.</summary>
    string PastaDados { get; }
    void Log(string texto);
    /// <summary>Roda na thread da interface.</summary>
    void NaTela(Action a);
    /// <summary>Avisa o hub que o estado/bandeja mudou (redesenha trilho e menu).</summary>
    void EstadoMudou();
    /// <summary>Cartão pronto de atalhos globais do programa (o hub grava e registra as teclas).</summary>
    UIElement CartaoAtalhos();
    /// <summary>Mostra um aviso curto no rodapé/bandeja.</summary>
    void Avisar(string texto);
    /// <summary>true quando o hub roda em autoteste (sem rede, sem aparelho, sem som).</summary>
    bool Teste { get; }
}

/// <summary>Contrato de um programa do FHub.</summary>
public interface IPrograma
{
    string Id { get; }
    string Nome { get; }
    /// <summary>Nome curto do trilho ("Lâmpada").</summary>
    string Curto { get; }
    string Versao { get; }
    /// <summary>Cor do programa (#RRGGBB) e o tom escuro dela (fundo do botão ligado).</summary>
    string Cor { get; }
    string CorEscura { get; }
    /// <summary>Ícone: chave de <see cref="Icones"/> ou dados de caminho SVG na grade 24.</summary>
    string Icone { get; }
    /// <summary>O que usa ("Wi-Fi", "Bluetooth", "USB").</summary>
    string Usa { get; }

    void Iniciar(IHub hub);
    /// <summary>Hub fechando (faz a ação "ao fechar o FHub").</summary>
    void Parar();
    Estado Estado { get; }
    Pagina CriarPagina();
    IEnumerable<ItemBandeja> Bandeja();
    IEnumerable<AcaoAtalho> Atalhos();
}
