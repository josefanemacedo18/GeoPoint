using System.Text.Json.Serialization;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Geometry;

namespace GeoPoint.Core.Model;

public enum LotUse
{
    Lote = 0,
    Gleba = 1,
    SistemaViario = 2,
    AreaVerde = 3,
    AreaInstitucional = 4,
    App = 5,
    Servidao = 6,
    ReservaLegal = 7,
    AreaNaoEdificavel = 8,
    Remanescente = 9,
    Outro = 10,
    /// <summary>Lote privativo (unidade autônoma) de condomínio de lotes.</summary>
    UnidadePrivativa = 11,
    /// <summary>Área comum de condomínio (lazer, portaria, área verde interna).</summary>
    AreaComum = 12,
    /// <summary>Via privada (interna) de condomínio de lotes.</summary>
    ViaPrivada = 13,
}

public enum LotStatus { Ativo = 0, Arquivado = 1 }

public enum OrientationMode
{
    /// <summary>Norte verdadeiro definido no projeto Revit (Localização do projeto).</summary>
    ProjectTrueNorth = 0,
    /// <summary>Azimute informado para uma linha que parte do ponto de referência.</summary>
    EdgeAzimuth = 1,
    /// <summary>Dois pontos com coordenadas conhecidas.</summary>
    TwoPoints = 2,
    /// <summary>O topo da vista em que o ponto foi definido é o norte (desenho feito com o norte para cima).</summary>
    ViewUp = 3,
}

public enum PrecisionClass
{
    GoogleMapsEarth = 0,
    GpsNavegacao = 1,
    Qgis = 2,
    GnssRtk = 3,
    MarcoOficial = 4,
    Desconhecida = 5,
}

public enum OperationType { Desmembramento = 0, Remembramento = 1, Parcelamento = 2 }

/// <summary>Tipo de confrontante de uma divisa.</summary>
public enum ConfrontanteTipo
{
    /// <summary>Texto livre (proprietário, área etc.) ou sugestão automática quando vazio.</summary>
    Texto = 0,
    /// <summary>Outro lote do projeto (o nome acompanha o lote).</summary>
    Lote = 1,
    /// <summary>Via cadastrada no projeto.</summary>
    Via = 2,
}

/// <summary>Lado do lote em que fica a divisa (visto da via, de frente para o lote).</summary>
public enum LadoLote
{
    Automatico = 0,
    Frente = 1,
    Fundos = 2,
    LateralDireita = 3,
    LateralEsquerda = 4,
    Outro = 5,
}

/// <summary>Numeração dos vértices.</summary>
public enum VertexNumbering
{
    /// <summary>Numeração única no projeto inteiro (registro de vértices).</summary>
    Projeto = 0,
    /// <summary>Numeração única por quadra.</summary>
    Quadra = 1,
    /// <summary>Cada lote começa em P-01.</summary>
    Lote = 2,
}

public static class LadoInfo
{
    public static string Label(LadoLote l) => l switch
    {
        LadoLote.Frente => "Frente",
        LadoLote.Fundos => "Fundos",
        LadoLote.LateralDireita => "Lateral direita",
        LadoLote.LateralEsquerda => "Lateral esquerda",
        LadoLote.Outro => "Outro",
        _ => "Automático",
    };

    /// <summary>Expressão usada no memorial ("pela frente", "pelos fundos"...).</summary>
    public static string Phrase(LadoLote l) => l switch
    {
        LadoLote.Frente => "pela frente",
        LadoLote.Fundos => "pelos fundos",
        LadoLote.LateralDireita => "pela lateral direita",
        LadoLote.LateralEsquerda => "pela lateral esquerda",
        _ => "",
    };
}

public static class LotUseInfo
{
    public static string Label(LotUse u) => u switch
    {
        LotUse.Lote => "Lote",
        LotUse.Gleba => "Gleba",
        LotUse.SistemaViario => "Sistema viário",
        LotUse.AreaVerde => "Área verde",
        LotUse.AreaInstitucional => "Área institucional",
        LotUse.App => "APP",
        LotUse.Servidao => "Servidão",
        LotUse.ReservaLegal => "Reserva legal",
        LotUse.AreaNaoEdificavel => "Área não edificável",
        LotUse.Remanescente => "Remanescente",
        LotUse.UnidadePrivativa => "Unidade privativa",
        LotUse.AreaComum => "Área comum",
        LotUse.ViaPrivada => "Via privada",
        _ => "Outro",
    };

    /// <summary>Usos que representam restrições/descontos dentro de outros lotes.</summary>
    public static bool IsDeduction(LotUse u) => u is LotUse.App or LotUse.Servidao or LotUse.ReservaLegal or LotUse.AreaNaoEdificavel;

    /// <summary>Cor padrão (RGB) para mapas e KML.</summary>
    public static (byte R, byte G, byte B) DefaultColor(LotUse u) => u switch
    {
        LotUse.Lote => (255, 214, 102),
        LotUse.Gleba => (200, 200, 200),
        LotUse.SistemaViario => (160, 160, 160),
        LotUse.AreaVerde => (112, 191, 90),
        LotUse.AreaInstitucional => (110, 160, 230),
        LotUse.App => (40, 140, 70),
        LotUse.Servidao => (230, 120, 60),
        LotUse.ReservaLegal => (30, 110, 50),
        LotUse.AreaNaoEdificavel => (230, 90, 90),
        LotUse.Remanescente => (210, 180, 140),
        LotUse.UnidadePrivativa => (250, 190, 120),
        LotUse.AreaComum => (150, 210, 170),
        LotUse.ViaPrivada => (185, 185, 160),
        _ => (180, 140, 210),
    };

    public static IReadOnlyList<LotUse> All { get; } = Enum.GetValues<LotUse>();

    /// <summary>Usos do condomínio de lotes (unidades, áreas comuns e vias privadas).</summary>
    public static bool IsCondominio(LotUse u) => u is LotUse.UnidadePrivativa or LotUse.AreaComum or LotUse.ViaPrivada;

    /// <summary>Usos que são lotes para edificar (regras de área e testada mínimas).</summary>
    public static bool IsBuildable(LotUse u) => u is LotUse.Lote or LotUse.UnidadePrivativa;
}

public static class PrecisionInfo
{
    public static string Label(PrecisionClass p) => p switch
    {
        PrecisionClass.GoogleMapsEarth => "Google Maps / Google Earth",
        PrecisionClass.GpsNavegacao => "GPS de navegação / celular",
        PrecisionClass.Qgis => "QGIS / base cartográfica",
        PrecisionClass.GnssRtk => "GNSS geodésico (RTK/PPP)",
        PrecisionClass.MarcoOficial => "Marco geodésico oficial",
        _ => "Desconhecida",
    };

    /// <summary>Precisão horizontal típica (m) — apenas indicativa.</summary>
    public static double TypicalMeters(PrecisionClass p) => p switch
    {
        PrecisionClass.GoogleMapsEarth => 5.0,
        PrecisionClass.GpsNavegacao => 5.0,
        PrecisionClass.Qgis => 2.0,
        PrecisionClass.GnssRtk => 0.05,
        PrecisionClass.MarcoOficial => 0.05,
        _ => 10.0,
    };
}

/// <summary>Aresta serializável (metros, coordenadas internas do Revit).</summary>
public sealed class EdgeDto
{
    /// <summary>"L" reta, "A" arco.</summary>
    public string K { get; set; } = "L";
    public double X1 { get; set; }
    public double Y1 { get; set; }
    public double X2 { get; set; }
    public double Y2 { get; set; }
    /// <summary>Ponto intermediário do arco.</summary>
    public double MX { get; set; }
    public double MY { get; set; }
    /// <summary>Elementos de origem (UniqueId do Revit).</summary>
    public List<string> Src { get; set; } = new();

    public Curve2 ToCurve()
    {
        var a = new Vec2(X1, Y1); var b = new Vec2(X2, Y2);
        return K == "A" ? CurveFactory.FromThreePoints(a, new Vec2(MX, MY), b) : new LineCurve(a, b);
    }

    public static EdgeDto FromCurve(Curve2 c, IEnumerable<string>? src = null)
    {
        var d = new EdgeDto { X1 = c.Start.X, Y1 = c.Start.Y, X2 = c.End.X, Y2 = c.End.Y };
        if (c is ArcCurve)
        {
            d.K = "A";
            var m = c.Mid;
            d.MX = m.X; d.MY = m.Y;
        }
        else
        {
            var m = c.Mid;
            d.MX = m.X; d.MY = m.Y;
        }
        if (src is not null) d.Src = src.Distinct().ToList();
        return d;
    }
}

public sealed class PointDto
{
    public double X { get; set; }
    public double Y { get; set; }
    public Vec2 ToVec() => new(X, Y);
}

/// <summary>Atributos de uma divisa do lote, identificada pelo ponto médio.</summary>
public sealed class EdgeInfo
{
    public double MX { get; set; }
    public double MY { get; set; }
    /// <summary>Texto do confrontante (usado quando Tipo = Texto).</summary>
    public string Confrontante { get; set; } = "";
    public ConfrontanteTipo Tipo { get; set; } = ConfrontanteTipo.Texto;
    /// <summary>Lote confrontante (Tipo = Lote).</summary>
    public string LotId { get; set; } = "";
    /// <summary>Via confrontante (Tipo = Via).</summary>
    public string ViaId { get; set; } = "";
    /// <summary>Lado definido pelo usuário (Automático = calculado pela testada).</summary>
    public LadoLote Lado { get; set; } = LadoLote.Automatico;
    public bool Testada { get; set; }
    /// <summary>Recuo/afastamento (m) para cálculo de área edificável.</summary>
    public double? Recuo { get; set; }
    /// <summary>Tipo de limite do INCRA (LA1…LA7 artificiais, LN1…LN6 naturais); vazio = não informado.</summary>
    public string TipoLimite { get; set; } = "";
    /// <summary>CNS do cartório da matrícula do confrontante (SIGEF/anuência).</summary>
    public string ConfrontanteCns { get; set; } = "";
    /// <summary>Matrícula do imóvel confrontante (texto; o lote do projeto usa a matrícula dele).</summary>
    public string ConfrontanteMatricula { get; set; } = "";

    public bool IsEmpty =>
        string.IsNullOrWhiteSpace(Confrontante) && Tipo == ConfrontanteTipo.Texto && !Testada && Recuo is null && Lado == LadoLote.Automatico &&
        string.IsNullOrWhiteSpace(TipoLimite) && string.IsNullOrWhiteSpace(ConfrontanteCns) && string.IsNullOrWhiteSpace(ConfrontanteMatricula);

    public EdgeInfo CloneAt(Vec2 mid) => new()
    {
        MX = mid.X, MY = mid.Y, Confrontante = Confrontante, Tipo = Tipo, LotId = LotId, ViaId = ViaId,
        Lado = Lado, Testada = Testada, Recuo = Recuo,
        TipoLimite = TipoLimite, ConfrontanteCns = ConfrontanteCns, ConfrontanteMatricula = ConfrontanteMatricula,
    };
}

/// <summary>Vértice do registro único do projeto (numeração estável).</summary>
public sealed class VertexRecord
{
    /// <summary>Número no projeto (P-01 = 1).</summary>
    public int Number { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    /// <summary>Número do vértice em cada quadra em que aparece.</summary>
    public Dictionary<string, int> QuadraNumbers { get; set; } = new();
    public DateTime Created { get; set; } = DateTime.Now;
}

/// <summary>Comportamento da ponta de uma via no desenho esquemático.</summary>
public enum ViaPonta { Termina = 0, Prolonga = 1 }

/// <summary>Via (rua, avenida, estrada) usada como confrontante e no desenho esquemático.</summary>
public sealed class ViaRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Nome { get; set; } = "Rua";
    /// <summary>Pista: largura do leito de meio-fio a meio-fio (m).</summary>
    public double Largura { get; set; } = 7;
    /// <summary>Largura de cada calçada (m).</summary>
    public double Calcada { get; set; } = 2;
    /// <summary>Prolongamento das pontas além da última testada (m), quando não há cruzamento.</summary>
    public double Prolongamento { get; set; }
    /// <summary>
    /// Linhas do meio-fio do lado dos lotes, selecionadas no desenho (coordenadas internas, m). Quando informadas,
    /// a rua é desenhada a partir delas: a pista (Largura) vai do meio-fio até o meio-fio oposto.
    /// </summary>
    public List<List<PointDto>> MeioFio { get; set; } = new();
    /// <summary>Via existente, projetada (aberta pelo loteamento) ou prolongamento.</summary>
    public ViaSituacao Situacao { get; set; } = ViaSituacao.Existente;
    /// <summary>Via de uso controlado (loteamento de acesso controlado): continua pública, com permissão de uso.</summary>
    public bool AcessoControlado { get; set; }
    /// <summary>Via privada de condomínio de lotes (não é doada ao município).</summary>
    public bool Privada { get; set; }
    public override string ToString() => Nome;
}

/// <summary>Cruzamento de 2, 3 ou 4 vias (desenho esquemático).</summary>
public sealed class CruzamentoRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public List<string> ViaIds { get; set; } = new();
    /// <summary>Vias que atravessam o cruzamento (seguem do outro lado).</summary>
    public List<string> Atravessam { get; set; } = new();
    /// <summary>Raio de concordância do meio-fio nas esquinas (m).</summary>
    public double RaioEsquina { get; set; } = 2;
    /// <summary>Comprimento desenhado além do cruzamento para as vias que atravessam (m).</summary>
    public double Continuacao { get; set; } = 15;
}

public sealed class AnnotationRecord
{
    public string ViewId { get; set; } = "";
    public List<string> ElementIds { get; set; } = new();
    /// <summary>Chaves das anotações (divisas/vértices) para não repetir entre lotes vizinhos.</summary>
    public List<string> Keys { get; set; } = new();
    /// <summary>Escala da vista quando a anotação foi feita (para refazer se a escala mudar).</summary>
    public int Scale { get; set; }
}

public sealed class HistoryEntry
{
    public DateTime Date { get; set; } = DateTime.Now;
    public string Description { get; set; } = "";
    public double Area { get; set; }
    public double Perimeter { get; set; }
}

public sealed class LotRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Fase do projeto a que o lote pertence.</summary>
    public string FaseId { get; set; } = "";
    public string Nome { get; set; } = "";
    public string Quadra { get; set; } = "";
    public string Numero { get; set; } = "";
    public LotUse Uso { get; set; } = LotUse.Lote;
    public LotStatus Status { get; set; } = LotStatus.Ativo;
    /// <summary>Lote remanescente de um desmembramento.</summary>
    public bool IsRemanescente { get; set; }

    // Dados de cada lote (cada lote é um imóvel com a sua matrícula): só aqui, nunca nos Dados do Imóvel.
    public string Matricula { get; set; } = "";
    /// <summary>Proprietário(s) do lote como texto dos documentos (gerado da lista <see cref="Proprietarios"/>).</summary>
    public string Proprietario { get; set; } = "";
    public string Documento { get; set; } = "";
    /// <summary>Proprietários do lote (um ou mais), com o CPF/CNPJ de cada um.</summary>
    public List<OwnerRecord> Proprietarios { get; set; } = new();
    public string Endereco { get; set; } = "";
    /// <summary>Inscrição municipal (cadastro imobiliário / IPTU) do lote.</summary>
    public string InscricaoMunicipal { get; set; } = "";
    /// <summary>CCIR do imóvel rural (deste lote/matrícula).</summary>
    public string Ccir { get; set; } = "";
    /// <summary>CAR do imóvel rural (deste lote/matrícula).</summary>
    public string Car { get; set; } = "";
    public string Observacoes { get; set; } = "";
    /// <summary>Cor da hachura escolhida para o lote ("#RRGGBB"); vazio = a cor automática (pela ordem dos lotes).</summary>
    public string HatchColor { get; set; } = "";

    /// <summary>Grava os proprietários do lote (lista e texto).</summary>
    public void SetOwners(IEnumerable<OwnerRecord> list)
    {
        Proprietarios = Owners.Clean(list);
        Proprietario = Owners.Names(Proprietarios);
        Documento = Owners.Documents(Proprietarios);
    }

    /// <summary>Copia os proprietários de outro lote (lista, nomes e CPF/CNPJ).</summary>
    public void CopyOwnersFrom(LotRecord other) => SetOwners(Owners.ForEdit(other.Proprietarios, other.Proprietario, other.Documento));
    public double? AreaTitulo { get; set; }
    public double? PerimetroTitulo { get; set; }
    /// <summary>Medidas e descrição do título (retificação de área).</summary>
    public TitleRecord Titulo { get; set; } = new();
    /// <summary>Cadeia de titularidade (atos da matrícula).</summary>
    public List<TitularidadeEntry> Cadeia { get; set; } = new();
    /// <summary>Documentos com validade (CCIR, CAR, certidões…).</summary>
    public List<CertidaoRecord> Certidoes { get; set; } = new();
    /// <summary>Ocupantes da unidade (REURB).</summary>
    public List<OccupantRecord> Ocupantes { get; set; } = new();
    /// <summary>Fração ideal informada (0–1) para condomínio de lotes com critério manual.</summary>
    public double? FracaoIdeal { get; set; }

    public List<EdgeDto> Outer { get; set; } = new();
    public List<List<EdgeDto>> Holes { get; set; } = new();

    /// <summary>Elevação (pés, coordenadas internas) do plano das linhas de origem.</summary>
    public double ZFeet { get; set; }
    /// <summary>"ModelLine", "DetailLine", "Cad" ou "Mixed".</summary>
    public string SourceKind { get; set; } = "ModelLine";
    /// <summary>UniqueId da vista (para linhas de detalhe).</summary>
    public string SourceViewId { get; set; } = "";
    /// <summary>UniqueId do plano de trabalho (linhas de modelo).</summary>
    public string SketchPlaneId { get; set; } = "";

    public List<EdgeInfo> EdgeInfos { get; set; } = new();

    /// <summary>Vértice inicial escolhido para a descrição (coordenadas internas, m).</summary>
    /// <summary>Lote de origem quando este é uma cópia feita ao criar uma fase.</summary>
    public string OrigemId { get; set; } = "";
    /// <summary>Ponto de referência do lote (coordenada mostrada no mapa das pranchas); null = vértice inicial (P-01).</summary>
    public double? RefX { get; set; }
    public double? RefY { get; set; }
    public double? StartX { get; set; }
    public double? StartY { get; set; }
    /// <summary>Sentido da descrição (null = padrão das configurações).</summary>
    public bool? Clockwise { get; set; }

    public double? AreaEdificavel { get; set; }
    public double? AreaSuperficial { get; set; }
    /// <summary>Altitudes dos vértices (chave "x;y" com 3 casas).</summary>
    public Dictionary<string, double> VertexElevations { get; set; } = new();

    public List<AnnotationRecord> Annotations { get; set; } = new();
    public string PropertyLineId { get; set; } = "";
    public List<string> FilledRegionIds { get; set; } = new();
    public List<string> AuxElementIds { get; set; } = new();
    /// <summary>
    /// Vértices inseridos pelo usuário sobre as divisas (mudança de confrontante ao longo de uma divisa).
    /// São reaplicados quando a geometria do lote é atualizada.
    /// </summary>
    public List<PointDto> ExtraVertices { get; set; } = new();
    /// <summary>Hachuras do lote (por vista).</summary>
    public List<AnnotationRecord> Hatches { get; set; } = new();

    public List<HistoryEntry> History { get; set; } = new();
    public DateTime Created { get; set; } = DateTime.Now;
    public DateTime Modified { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            string n;
            if (string.IsNullOrWhiteSpace(Nome)) n = IsRemanescente ? "Lote Remanescente" : Uso == LotUse.Lote ? "Lote" : LotUseInfo.Label(Uso);
            else if ((Uso is LotUse.Lote or LotUse.Remanescente) && char.IsDigit(Nome.Trim()[0])) n = "Lote " + Nome.Trim();
            else n = Nome.Trim();
            if (IsRemanescente && !string.IsNullOrWhiteSpace(Nome) && !n.Contains("emanescente", StringComparison.OrdinalIgnoreCase)) n += " (Remanescente)";
            if (!string.IsNullOrWhiteSpace(Quadra)) n += $" – Quadra {Quadra}";
            return n;
        }
    }

    public IEnumerable<string> AllSources() => Outer.Concat(Holes.SelectMany(h => h)).SelectMany(e => e.Src).Distinct();

    public Region ToRegion(bool includeHoles = true)
    {
        var outer = new Ring(Outer.Select(e => e.ToCurve()).ToList());
        var holes = includeHoles ? Holes.Where(h => h.Count > 0).Select(h => new Ring(h.Select(e => e.ToCurve()).ToList())).ToList() : new List<Ring>();
        return new Region(outer, holes);
    }

    public static string VertexKey(Vec2 p) => FormattableString.Invariant($"{p.X:0.000};{p.Y:0.000}");
}

/// <summary>Edificação existente (área edificada) dentro de um lote, desenhada com linhas.</summary>
public sealed class BuildingRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FaseId { get; set; } = "";
    /// <summary>Lote onde a edificação está (reatribuído automaticamente se o lote for desmembrado/remembrado).</summary>
    public string LotId { get; set; } = "";
    public string Nome { get; set; } = "Edificação 1";
    public string Uso { get; set; } = "Residencial";
    public int Pavimentos { get; set; } = 1;
    /// <summary>Área construída informada (todos os pavimentos); null = área de projeção × pavimentos.</summary>
    public double? AreaConstruidaInformada { get; set; }
    public string Observacoes { get; set; } = "";
    // Averbação de construção/demolição.
    public BuildingStatus Situacao { get; set; } = BuildingStatus.AAverbar;
    /// <summary>Alvará de construção (ou de demolição).</summary>
    public string Alvara { get; set; } = "";
    public DateTime? AlvaraData { get; set; }
    /// <summary>Projeto/planta aprovada (número do processo).</summary>
    public string PlantaAprovada { get; set; } = "";
    public string HabiteSe { get; set; } = "";
    public DateTime? HabiteSeData { get; set; }
    /// <summary>CND da obra (Receita Federal) / CNO.</summary>
    public string Cnd { get; set; } = "";
    public string Cno { get; set; } = "";
    public DateTime? DataConclusao { get; set; }
    /// <summary>Tipo construtivo ("alvenaria", "madeira", "mista").</summary>
    public string Construcao { get; set; } = "";
    public List<EdgeDto> Outer { get; set; } = new();
    /// <summary>Linhas do Revit que formam a edificação (UniqueId).</summary>
    public List<string> SourceIds { get; set; } = new();
    /// <summary>Elementos desenhados pelo GeoPoint (hachura, rótulo, afastamentos) por vista.</summary>
    public List<AnnotationRecord> Drawings { get; set; } = new();

    public Region ToRegion() => new(new Ring(Outer.Select(e => e.ToCurve()).ToList()));
}

/// <summary>Quadro de referência das coordenadas compartilhadas do Revit (capturado do documento).</summary>
public sealed class SharedFrame
{
    /// <summary>Coordenadas compartilhadas (m) da origem interna.</summary>
    public double OriginE { get; set; }
    public double OriginN { get; set; }
    /// <summary>Ângulo (rad, anti-horário) do eixo X interno no quadro compartilhado (norte verdadeiro = +Y).</summary>
    public double AngleRad { get; set; }
    /// <summary>Elevação compartilhada (m) da origem interna.</summary>
    public double OriginElevation { get; set; }
    /// <summary>Diagnóstico: ângulo informado em ProjectPosition.Angle (rad).</summary>
    public double ReportedAngleRad { get; set; }
    /// <summary>Diagnóstico: como o ângulo foi obtido.</summary>
    public string Method { get; set; } = "";

    public Vec2 ToShared(Vec2 internalM) => new Vec2(OriginE, OriginN) + internalM.Rotate(AngleRad);
}

public sealed class GeoReferenceRecord
{
    public bool IsSet { get; set; }
    /// <summary>Ponto de referência (coordenadas internas, m).</summary>
    public double AnchorX { get; set; }
    public double AnchorY { get; set; }
    public double AnchorZFeet { get; set; }
    public string AnchorLabel { get; set; } = "";

    /// <summary>Coordenadas geodésicas do ponto (SIRGAS 2000).</summary>
    public double Lat { get; set; }
    public double Lon { get; set; }
    /// <summary>Altitude informada (m) – usada como altura do plano topográfico.</summary>
    public double Height { get; set; }

    /// <summary>Como o usuário informou a coordenada (texto original) – para registro.</summary>
    public string InputText { get; set; } = "";
    public CrsKind InputKind { get; set; } = CrsKind.Geographic;
    public DatumId InputDatum { get; set; } = DatumId.Wgs84;

    public OrientationMode Mode { get; set; } = OrientationMode.ProjectTrueNorth;
    /// <summary>Rotação (rad, anti-horária) das coordenadas internas para o sistema leste-norte verdadeiro.</summary>
    public double RotationRad { get; set; }
    public double? EdgeAzimuthDeg { get; set; }

    // Segundo ponto (modo dois pontos).
    public double? P2X { get; set; }
    public double? P2Y { get; set; }
    public double? P2Lat { get; set; }
    public double? P2Lon { get; set; }
    /// <summary>Diferença entre a distância do desenho e a distância calculada pelas coordenadas (m).</summary>
    public double? TwoPointDistanceDiff { get; set; }
    /// <summary>Diferença entre a rotação calculada e o norte verdadeiro do projeto (graus).</summary>
    public double? TwoPointRotationDiffDeg { get; set; }

    public PrecisionClass Precision { get; set; } = PrecisionClass.GoogleMapsEarth;
    public DateTime SetAt { get; set; } = DateTime.Now;
    /// <summary>O usuário já confirmou qual é o norte do desenho (tela x norte do Revit).</summary>
    public bool NorthConfirmed { get; set; }
}

/// <summary>
/// Base das medidas do projeto: em que plano saem as distâncias, os azimutes e a área (cotas do desenho, pranchas, quadros, memorial,
/// planilha, Google Earth). Definida pelo documento de origem (coordenadas UTM de cartório e prefeitura = plano UTM; SIGEF/SGL e
/// levantamento topográfico = terreno) ou pelo usuário. Sem definir, vale o que estiver nas Configurações do memorial.
/// </summary>
public sealed class MeasureRecord
{
    public bool Definida { get; set; }
    public GeoPoint.Core.Settings.AzimuthType Azimute { get; set; } = GeoPoint.Core.Settings.AzimuthType.TrueLocal;
    public GeoPoint.Core.Settings.DistanceType Distancia { get; set; } = GeoPoint.Core.Settings.DistanceType.Horizontal;
    public GeoPoint.Core.Settings.AreaType Area { get; set; } = GeoPoint.Core.Settings.AreaType.Local;
    /// <summary>Fuso UTM fixo do projeto (0 = pelo ponto de referência): o do documento das coordenadas.</summary>
    public int FusoUtm { get; set; }
    public bool FusoSul { get; set; } = true;
    /// <summary>De onde veio a escolha (ex.: "detectada no documento: distâncias no plano UTM").</summary>
    public string Origem { get; set; } = "";
    public DateTime? DefinidaEm { get; set; }
}

/// <summary>Um proprietário (nome e CPF/CNPJ).</summary>
public sealed class OwnerRecord
{
    public string Nome { get; set; } = "";
    public string Documento { get; set; } = "";
}

/// <summary>Lista de proprietários ⇄ texto usado nos documentos ("A e B", "000… e 111…").</summary>
public static class Owners
{
    private static string Join(IReadOnlyList<string> xs) =>
        xs.Count <= 1 ? string.Join("", xs) : string.Join(", ", xs.Take(xs.Count - 1)) + " e " + xs[^1];

    /// <summary>Nomes juntos: "A", "A e B", "A, B e C".</summary>
    public static string Names(IEnumerable<OwnerRecord> list) => Join(Clean(list).Select(o => o.Nome).ToList());

    /// <summary>CPF/CNPJ juntos, na ordem dos nomes.</summary>
    public static string Documents(IEnumerable<OwnerRecord> list) => Join(Clean(list).Select(o => o.Documento.Trim()).Where(d => d.Length > 0).ToList());

    /// <summary>Só os proprietários com nome, sem espaços nas pontas.</summary>
    public static List<OwnerRecord> Clean(IEnumerable<OwnerRecord> list) =>
        list.Where(o => !string.IsNullOrWhiteSpace(o.Nome)).Select(o => new OwnerRecord { Nome = o.Nome.Trim(), Documento = (o.Documento ?? "").Trim() }).ToList();

    /// <summary>A lista para editar: a guardada ou, em projetos antigos, um proprietário com o texto que existia.</summary>
    public static List<OwnerRecord> ForEdit(List<OwnerRecord>? list, string name, string doc)
    {
        // A lista vale enquanto bate com o texto (o texto pode ter sido mudado por uma operação ou por versões antigas).
        if (list is { Count: > 0 } && Names(list) == (name ?? "").Trim() && Documents(list) == (doc ?? "").Trim())
            return list.Select(o => new OwnerRecord { Nome = o.Nome, Documento = o.Documento }).ToList();
        return string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(doc)
            ? new List<OwnerRecord>()
            : new List<OwnerRecord> { new() { Nome = (name ?? "").Trim(), Documento = (doc ?? "").Trim() } };
    }
}

/// <summary>
/// Dados comuns do processo e da localização (valem para todos os lotes). Desde a 1.12 proprietários, matrícula, endereço, inscrição
/// municipal, CCIR e CAR são de cada lote (<see cref="LotRecord"/>): os campos deles aqui são só das versões anteriores e passam para
/// os lotes ao abrir o projeto.
/// </summary>
public sealed class ProjectInfo
{
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Proprietario { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Documento { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public List<OwnerRecord> Proprietarios { get; set; } = new();
    public string Denominacao { get; set; } = "Lote Urbano";
    /// <summary>"Urbano" ou "Rural".</summary>
    public string TipoImovel { get; set; } = "Urbano";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Endereco { get; set; } = "";
    public string Bairro { get; set; } = "";
    public string Municipio { get; set; } = "";
    public string UF { get; set; } = "";
    public string Comarca { get; set; } = "";
    public string Cartorio { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Matricula { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string InscricaoMunicipal { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Ccir { get; set; } = "";
    /// <summary>Até a 1.11 (passa para os lotes).</summary>
    public string Car { get; set; } = "";
    public string Finalidade { get; set; } = "";
    public string RrtArt { get; set; } = "";
    public string RuleProfileName { get; set; } = "";
    /// <summary>
    /// Situação inicial (até a 1.10 era editada aqui). Desde a 1.11 a situação é de cada fase (<see cref="FaseRecord.Situacao"/>):
    /// este valor só preenche fases sem situação.
    /// </summary>
    public string Situacao { get; set; } = "Regularização";
    public string Cep { get; set; } = "";
    /// <summary>Imagem de localização usada no carimbo das pranchas.</summary>
    public string ImagemLocalizacao { get; set; } = "";
    /// <summary>Dados do georreferenciamento (SIGEF, quadro de marcos).</summary>
    public GeorefInfo Georref { get; set; } = new();

    /// <summary>Situações das versões anteriores e os procedimentos do catálogo (1.18).</summary>
    public static IReadOnlyList<string> Situacoes { get; } = new[]
    {
        "Regularização", "Desmembramento", "Remembramento", "Unificação", "Desdobro", "Retificação de área",
        "Usucapião", "Loteamento", "Condomínio", "Levantamento planimétrico",
    }.Concat(GeoPoint.Core.Processes.ProcedureCatalog.All.Select(p => p.Nome)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

public sealed class OperationRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Fase em que a operação foi feita.</summary>
    public string FaseId { get; set; } = "";
    public OperationType Type { get; set; }
    public DateTime Date { get; set; } = DateTime.Now;
    public List<string> ParentIds { get; set; } = new();
    public List<string> ChildIds { get; set; } = new();
    public string Notes { get; set; } = "";
    /// <summary>Lote remanescente (desmembramento).</summary>
    public string RemanescenteId { get; set; } = "";
    /// <summary>Vistas e pranchas geradas para a operação (UniqueId).</summary>
    public List<string> GeneratedIds { get; set; } = new();
    /// <summary>
    /// Nome do procedimento escolhido ao registrar: o cálculo é o mesmo, muda o nome nos documentos
    /// (Desmembramento ou Desdobro; Remembramento ou Unificação). Vazio = o padrão do tipo.
    /// </summary>
    public string Procedimento { get; set; } = "";

    /// <summary>Nome do procedimento (o escolhido, ou o padrão do tipo).</summary>
    [JsonIgnore]
    public string Nome => ProcedureNames.Resolve(Type, Procedimento);

    [JsonIgnore]
    public string Label => $"{Nome} – {Date:dd/MM/yyyy HH:mm}";
}

/// <summary>
/// Nomes dos procedimentos de cada operação. Desmembramento e desdobro dividem um lote (mesmo cálculo); remembramento e unificação
/// juntam lotes (mesmo cálculo) – o que muda é como o procedimento aparece na prancha, no carimbo e no memorial.
/// </summary>
public static class ProcedureNames
{
    public static IReadOnlyList<string> For(OperationType t) => t switch
    {
        OperationType.Desmembramento => new[] { "Desmembramento", "Desdobro", "Desmembramento de gleba" },
        OperationType.Remembramento => new[] { "Remembramento", "Unificação", "Remembramento de glebas", "Unificação de glebas" },
        _ => new[] { "Parcelamento" },
    };

    public static string Default(OperationType t) => For(t)[0];

    /// <summary>O nome escolhido se for um dos nomes do tipo (sem diferenciar maiúsculas/acentos digitados); senão o padrão.</summary>
    public static string Resolve(OperationType t, string? chosen)
    {
        if (string.IsNullOrWhiteSpace(chosen)) return Default(t);
        return For(t).FirstOrDefault(x => Same(x, chosen)) ?? Default(t);
    }

    /// <summary>O nome é um procedimento de operação (de qualquer tipo)?</summary>
    public static OperationType? TypeOf(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        foreach (var t in new[] { OperationType.Desmembramento, OperationType.Remembramento })
            if (For(t).Any(x => Same(x, name))) return t;
        return null;
    }

    public static bool Same(string a, string b) =>
        string.Compare(a.Trim(), b.Trim(), System.Globalization.CultureInfo.GetCultureInfo("pt-BR"),
            System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) == 0;

    /// <summary>Verbo no infinitivo: "desmembrar", "desdobrar", "remembrar", "unificar".</summary>
    public static string Infinitive(string nome) => BaseKey(nome) switch
    {
        "desdobro" => "desdobrar",
        "remembramento" => "remembrar",
        "unificacao" => "unificar",
        "desmembramento" => "desmembrar",
        _ => "parcelar",
    };

    /// <summary>Particípio feminino: "desmembrada", "desdobrada", "remembrada", "unificada".</summary>
    public static string Participle(string nome) => Infinitive(nome)[..^2] + "ada";

    /// <summary>Particípio masculino com inicial maiúscula: "Remembrado", "Unificado".</summary>
    public static string ParticipleMasculine(string nome) { var s = Infinitive(nome)[..^2] + "ado"; return char.ToUpperInvariant(s[0]) + s[1..]; }

    /// <summary>"registrado" ou "registrada" conforme o gênero do nome (a unificação).</summary>
    public static string Registered(string nome) => nome + (BaseKey(nome) == "unificacao" ? " registrada" : " registrado");

    /// <summary>Com artigo: "do desmembramento", "do desdobro", "do remembramento", "da unificação".</summary>
    public static string WithArticle(string nome) => (BaseKey(nome) == "unificacao" ? "da " : "do ") + nome.ToLowerInvariant();

    /// <summary>O nome sem o complemento "de gleba(s)" (o verbo e o gênero são os do procedimento base).</summary>
    private static string BaseKey(string nome)
    {
        var k = Key(nome);
        foreach (var suf in new[] { " de glebas", " de gleba" })
            if (k.EndsWith(suf, StringComparison.Ordinal)) return k[..^suf.Length].Trim();
        return k;
    }

    private static string Key(string nome) =>
        new string(nome.Trim().ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
}

/// <summary>
/// Fase do projeto (ex.: 0 – Situação atual, 1 – Remembramento, 2 – Desmembramento). Cada fase parte dos lotes ativos
/// da fase anterior e tem seus próprios lotes, operações, numeração de vértices (começa do zero), vistas e pranchas.
/// </summary>
public sealed class FaseRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public int Numero { get; set; }
    public string Nome { get; set; } = "Situação atual";
    /// <summary>Situação do processo nesta fase (Regularização, Desmembramento...).</summary>
    public string Situacao { get; set; } = "";
    public string BaseFaseId { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    public string Notes { get; set; } = "";
    /// <summary>Vistas de trabalho da fase (UniqueId).</summary>
    public List<string> ViewIds { get; set; } = new();
    /// <summary>Linhas ocultadas pelo GeoPoint em cada vista da fase (vista → elementos).</summary>
    public Dictionary<string, List<string>> HiddenByView { get; set; } = new();
    /// <summary>Registro de vértices da fase.</summary>
    public List<VertexRecord> Vertices { get; set; } = new();
    public Dictionary<string, int> QuadraVertexCounters { get; set; } = new();
    /// <summary>Dados dos vértices (marco, código INCRA, método, precisões) pela posição (chave "x;y", como as altitudes).</summary>
    public Dictionary<string, MarcoRecord> Marcos { get; set; } = new();

    [JsonIgnore]
    public string Label => $"Fase {Numero} – {Nome}";
}

/// <summary>Ponto de controle importado (KML/KMZ, GPS): coordenadas geodésicas SIRGAS 2000/WGS 84.</summary>
public sealed class ControlPoint
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Nome { get; set; } = "";
    public string Descricao { get; set; } = "";
    public double Lat { get; set; }
    public double Lon { get; set; }
    public double? Altitude { get; set; }
    /// <summary>Arquivo de origem.</summary>
    public string Origem { get; set; } = "";
    /// <summary>Elementos desenhados (por vista).</summary>
    public List<AnnotationRecord> Drawings { get; set; } = new();
}

/// <summary>Prancha gerada pelo GeoPoint (para avisar antes de substituir uma prancha editada).</summary>
public sealed class GeneratedSheet
{
    public string Key { get; set; } = "";
    public string SheetId { get; set; } = "";
    public List<string> ViewIds { get; set; } = new();
    /// <summary>Impressão digital do conteúdo logo após a geração.</summary>
    public string Fingerprint { get; set; } = "";
    public string Title { get; set; } = "";
    public string FaseId { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
    /// <summary>Número da folha no projeto (FOLHA 01, 02...).</summary>
    public int Folha { get; set; }
    /// <summary>Lotes da prancha (contorno sobre a imagem de satélite).</summary>
    public List<string> LotIds { get; set; } = new();
    /// <summary>Espaço da imagem de localização na folha (mm); largura 0 = o modelo não tem o espaço.</summary>
    public double CroquiX0 { get; set; }
    public double CroquiY0 { get; set; }
    public double CroquiX1 { get; set; }
    public double CroquiY1 { get; set; }
    /// <summary>Elementos da imagem colocada (imagem e contorno), para trocar a imagem depois.</summary>
    public List<string> CroquiIds { get; set; } = new();
}

/// <summary>Imagem escolhida para uma prancha (ou como padrão geral/da fase), com o enquadramento.</summary>
public sealed class SheetImageChoice
{
    public string ImageId { get; set; } = "";
    /// <summary>Centro do recorte na imagem (0–1, a partir do canto superior esquerdo).</summary>
    public double CX { get; set; } = 0.5;
    public double CY { get; set; } = 0.5;
    /// <summary>1 = a imagem preenche o espaço (sobras das bordas cortadas); 2 = aproximada 2×…</summary>
    public double Zoom { get; set; } = 1;
    /// <summary>Desenhar o contorno do lote sobre a imagem (para conferir o enquadramento).</summary>
    public bool ShowOutline { get; set; }
    /// <summary>Largura do contorno em relação à largura do espaço (0,1–0,95).</summary>
    public double OutlineSize { get; set; } = 0.35;
    /// <summary>Contorno deslocado do centro do espaço (fração da largura e da altura; + direita, + baixo).</summary>
    public double OutlineDX { get; set; }
    public double OutlineDY { get; set; }
    /// <summary>Fixa nesta prancha: não muda quando se troca a imagem de toda a fase.</summary>
    public bool Locked { get; set; }

    public SheetImageChoice Clone() => (SheetImageChoice)MemberwiseClone();
}

/// <summary>Cores das hachuras dos lotes (as mesmas no Revit, nas pranchas e no Google Earth).</summary>
public static class LotPalette
{
    public static readonly (byte R, byte G, byte B)[] Colors =
    {
        (220, 60, 50), (40, 90, 210), (30, 150, 80), (225, 140, 20), (140, 60, 190), (20, 150, 170), (200, 50, 130), (110, 110, 30),
    };

    public static (byte R, byte G, byte B) Of(int index) => Colors[Math.Abs(index) % Colors.Length];

    /// <summary>Paleta para escolher a cor da hachura: cores que combinam entre si e se distinguem bem na prancha.</summary>
    public static readonly (string Name, byte R, byte G, byte B)[] Named =
    {
        ("Vermelho", 220, 60, 50), ("Azul", 40, 90, 210), ("Verde", 30, 150, 80), ("Laranja", 225, 140, 20),
        ("Roxo", 140, 60, 190), ("Turquesa", 20, 150, 170), ("Magenta", 200, 50, 130), ("Oliva", 110, 110, 30),
        ("Amarelo", 240, 210, 0), ("Marrom", 160, 82, 45), ("Azul-claro", 70, 160, 230), ("Verde-limão", 120, 190, 40),
        ("Coral", 240, 110, 90), ("Grafite", 90, 95, 105),
    };

    /// <summary>"#RRGGBB" → cor; null se o texto não for uma cor.</summary>
    public static (byte R, byte G, byte B)? Parse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex)) return null;
        string h = hex.Trim().TrimStart('#');
        if (h.Length != 6 || !int.TryParse(h, System.Globalization.NumberStyles.HexNumber, null, out int v)) return null;
        return ((byte)(v >> 16), (byte)((v >> 8) & 255), (byte)(v & 255));
    }

    public static string ToHex((byte R, byte G, byte B) c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// <summary>Cor do lote: a escolhida, ou a automática da posição dele.</summary>
    public static (byte R, byte G, byte B) For(LotRecord lot, int autoIndex) => Parse(lot.HatchColor) ?? Of(autoIndex);

    /// <summary>
    /// Paleta de uma prancha: posição k = a cor escolhida do lote que tem a posição k (ou a automática). As hachuras, a prévia e as
    /// convenções usam a mesma posição, então a cor escolhida aparece igual em tudo.
    /// </summary>
    public static List<(byte R, byte G, byte B)> SheetPalette(ParcelProject p, IReadOnlyDictionary<string, int> colors)
    {
        int n = Math.Max(Colors.Length, colors.Count == 0 ? 0 : colors.Values.Max() + 1);
        var res = Enumerable.Range(0, n).Select(Of).ToList();
        foreach (var (id, k) in colors)
            if (k >= 0 && k < n && p.FindLot(id) is { } l && Parse(l.HatchColor) is { } c) res[k] = c;
        return res;
    }

    /// <summary>Duas cores parecidas demais para distinguir lotes vizinhos na prancha (distância perceptual simples).</summary>
    public static bool Similar((byte R, byte G, byte B) a, (byte R, byte G, byte B) b)
    {
        double rm = (a.R + b.R) / 2.0, dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
        double d = Math.Sqrt((2 + rm / 256) * dr * dr + 4 * dg * dg + (2 + (255 - rm) / 256) * db * db);
        return d < 90;
    }
}

/// <summary>
/// Imagem de satélite (print ou imagem salva) guardada dentro do projeto para o espaço de localização das pranchas.
/// Os bytes ficam num registro separado do modelo (por <see cref="Id"/>); aqui ficam só os dados.
/// </summary>
public sealed class SatelliteImage
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    /// <summary>Fase (etapa) a que a imagem pertence; vazio = imagem geral (todas as pranchas).</summary>
    public string FaseId { get; set; } = "";
    /// <summary>Nome do arquivo de origem (ou "Print colado").</summary>
    public string Nome { get; set; } = "";
    public int Width { get; set; }
    public int Height { get; set; }
    /// <summary>Tamanho guardado (bytes do JPEG).</summary>
    public int Bytes { get; set; }
    public DateTime Added { get; set; } = DateTime.Now;
}

/// <summary>
/// Confrontante lido da certidão para uma linha desenhada pelo Desenhar Perímetro. Fica guardado até o Reconhecer Lotes
/// criar o lote desse contorno; aí vai para a divisa do lote (e sai desta lista).
/// </summary>
public sealed class PendingConfrontante
{
    /// <summary>A linha desenhada (coordenadas do modelo, m) com o UniqueId dela no Revit em <see cref="EdgeDto.Src"/>.</summary>
    public EdgeDto Line { get; set; } = new();
    /// <summary>Ponto dentro do perímetro desenhado: escolhe o lote certo quando a linha é divisa de dois lotes.</summary>
    public double IX { get; set; }
    public double IY { get; set; }
    public string Confrontante { get; set; } = "";
    public bool Testada { get; set; }
    /// <summary>Divisa escrita no documento ("Frente", "Fundos", "Lado direito", "Lado esquerdo"; vazio = automática).</summary>
    public string Lado { get; set; } = "";
    /// <summary>Arquivo de onde veio (certidão ou memorial).</summary>
    public string SourceFile { get; set; } = "";
    public DateTime Created { get; set; } = DateTime.Now;
}

/// <summary>Dados do GeoPoint gravados no documento do Revit.</summary>
public sealed class ParcelProject
{
    public int SchemaVersion { get; set; } = 1;
    public GeoReferenceRecord Reference { get; set; } = new();
    public SharedFrame Frame { get; set; } = new();
    /// <summary>Base das medidas do projeto (UTM, terreno ou elipsoide) e fuso UTM fixo: a mesma em todas as saídas.</summary>
    public MeasureRecord Medidas { get; set; } = new();
    public ProjectInfo Info { get; set; } = new();
    /// <summary>Lotes de todas as fases (use <see cref="PhaseLots"/> para os da fase ativa).</summary>
    public List<LotRecord> Lots { get; set; } = new();
    public List<OperationRecord> Operations { get; set; } = new();
    public List<FaseRecord> Fases { get; set; } = new();
    public string ActiveFaseId { get; set; } = "";
    /// <summary>Registro de vértices de versões anteriores (migrado para a Fase 0).</summary>
    [JsonPropertyName("Vertices")]
    public List<VertexRecord>? LegacyVertices { get; set; }
    [JsonPropertyName("QuadraVertexCounters")]
    public Dictionary<string, int>? LegacyQuadraCounters { get; set; }
    /// <summary>Desenhos esquemáticos de vias por vista (elementos criados).</summary>
    public List<AnnotationRecord> StreetDrawings { get; set; } = new();
    public List<ViaRecord> Vias { get; set; } = new();
    public List<CruzamentoRecord> Cruzamentos { get; set; } = new();
    public List<ControlPoint> ControlPoints { get; set; } = new();
    public List<GeneratedSheet> Sheets { get; set; } = new();
    /// <summary>Edificações (área edificada) desenhadas dentro dos lotes.</summary>
    public List<BuildingRecord> Buildings { get; set; } = new();
    /// <summary>Confrontantes das linhas desenhadas pela certidão, à espera do Reconhecer Lotes.</summary>
    public List<PendingConfrontante> PendingConfrontantes { get; set; } = new();
    /// <summary>Galeria de imagens de satélite do projeto (prints e imagens salvas).</summary>
    public List<SatelliteImage> SatelliteImages { get; set; } = new();
    /// <summary>Imagem padrão: "" = geral (todas as pranchas), id da fase = pranchas da fase.</summary>
    public Dictionary<string, SheetImageChoice> ImageDefaults { get; set; } = new();
    /// <summary>Imagem escolhida para cada prancha (chave da prancha), com o enquadramento.</summary>
    public Dictionary<string, SheetImageChoice> SheetImages { get; set; } = new();
    /// <summary>2 = galeria (1.8); 0/1 = imagem por fase da 1.7 (convertida ao abrir).</summary>
    public int ImagesVersion { get; set; }
    /// <summary>Procedimento e documentos de cada fase (1.18).</summary>
    public List<ProcessRecord> Processos { get; set; } = new();
    public List<ServidaoRecord> Servidoes { get; set; } = new();
    public List<SuperficieRecord> Superficies { get; set; } = new();
    public List<CondominioRecord> Condominios { get; set; } = new();
    /// <summary>Registro das alterações (as mais recentes no fim; limitado a <see cref="AuditLimit"/>).</summary>
    public List<AuditEntry> Audit { get; set; } = new();
    public const int AuditLimit = 3000;

    /// <summary>Processo da fase ativa (null = nenhum procedimento escolhido).</summary>
    [JsonIgnore]
    public ProcessRecord? Processo { get { var id = Fase.Id; return Processos.FirstOrDefault(x => x.FaseId == id); } }

    /// <summary>Processo da fase ativa, criado se ainda não existir.</summary>
    public ProcessRecord EnsureProcess()
    {
        var p = Processo;
        if (p is not null) return p;
        p = new ProcessRecord { FaseId = Fase.Id };
        Processos.Add(p);
        return p;
    }

    /// <summary>Acrescenta uma linha ao registro de alterações (descarta as mais antigas acima do limite).</summary>
    public void Log(string action, string details = "", string? user = null, DateTime? when = null)
    {
        Audit ??= new();
        Audit.Add(new AuditEntry { Date = when ?? DateTime.Now, User = user ?? SafeUser(), Action = action ?? "", Details = details ?? "" });
        if (Audit.Count > AuditLimit) Audit.RemoveRange(0, Audit.Count - AuditLimit);
    }

    private static string SafeUser() { try { return Environment.UserName; } catch { return ""; } }

    /// <summary>Dados do vértice na fase do lote (null = nenhum).</summary>
    public MarcoRecord? MarcoAt(LotRecord lot, GeoPoint.Core.Geometry.Vec2 p)
    {
        var f = FindFase(lot.FaseId) ?? Fase;
        return f.Marcos.TryGetValue(LotRecord.VertexKey(p), out var m) ? m : null;
    }

    /// <summary>Edificações da fase ativa.</summary>
    [JsonIgnore] public IEnumerable<BuildingRecord> PhaseBuildings => Buildings.Where(b => b.FaseId == Fase.Id);

    public ViaRecord? FindVia(string? id) => string.IsNullOrWhiteSpace(id) ? null : Vias.FirstOrDefault(v => v.Id == id);

    /// <summary>Lote resultante de desmembramento/remembramento (ou cópia, numa fase, de um lote resultante).</summary>
    public bool IsOperationResult(LotRecord lot)
    {
        var cur = lot;
        for (int depth = 0; cur is not null && depth < 20; depth++)
        {
            var id = cur.Id;
            if (Operations.Any(o => o.ChildIds.Contains(id))) return true;
            cur = string.IsNullOrEmpty(cur.OrigemId) ? null : FindLot(cur.OrigemId);
        }
        return false;
    }

    /// <summary>Operação que gerou o lote (a mais recente), se houver.</summary>
    public OperationRecord? OperationOf(LotRecord lot) =>
        Operations.Where(o => o.ChildIds.Contains(lot.Id)).OrderByDescending(o => o.Date).FirstOrDefault();

    /// <summary>Matrícula do lote (só o lote tem matrícula; lote resultante de operação sem matrícula fica sem).</summary>
    public string EffectiveMatricula(LotRecord lot) => (lot.Matricula ?? "").Trim();

    /// <summary>Proprietário(s) do lote.</summary>
    public string EffectiveOwner(LotRecord lot) => (lot.Proprietario ?? "").Trim();

    /// <summary>CPF/CNPJ do(s) proprietário(s) do lote.</summary>
    public string EffectiveDocumento(LotRecord lot) => (lot.Documento ?? "").Trim();

    /// <summary>Proprietário do lote vizinho para o nome do confrontante (vazio = desconhecido: aparece o nome do lote).</summary>
    public string ConfrontanteOwner(LotRecord nb) => (nb.Proprietario ?? "").Trim();

    /// <summary>Versão dos dados dos lotes: 2 = proprietários, matrícula, endereço, inscrição, CCIR e CAR nos lotes (1.12).</summary>
    public int LotDataVersion { get; set; }

    /// <summary>
    /// 1.12: os dados que eram do imóvel passam para os lotes, valendo exatamente como valiam: cada lote sem o dado recebe o que
    /// estava nos Dados do Imóvel (lote resultante de operação sem matrícula continua sem matrícula, inscrição, CCIR e CAR).
    /// </summary>
    public void MigrateLotData()
    {
        if (LotDataVersion >= 2) return;
        var info = Info ?? new ProjectInfo();
        string infoOwner = (info.Proprietario ?? "").Trim(), infoDoc = (info.Documento ?? "").Trim();
        foreach (var lot in Lots)
        {
            bool opResult = IsOperationResult(lot);
            if (string.IsNullOrWhiteSpace(lot.Proprietario))
            {
                if (infoOwner.Length > 0 || infoDoc.Length > 0)
                    lot.SetOwners(Owners.ForEdit(info.Proprietarios, infoOwner, infoDoc));
            }
            else if (string.IsNullOrWhiteSpace(lot.Documento) && string.Equals(lot.Proprietario.Trim(), infoOwner, StringComparison.OrdinalIgnoreCase))
                lot.Documento = infoDoc;
            if (string.IsNullOrWhiteSpace(lot.Endereco)) lot.Endereco = (info.Endereco ?? "").Trim();
            if (!opResult)
            {
                if (string.IsNullOrWhiteSpace(lot.Matricula)) lot.Matricula = (info.Matricula ?? "").Trim();
                if (string.IsNullOrWhiteSpace(lot.InscricaoMunicipal)) lot.InscricaoMunicipal = (info.InscricaoMunicipal ?? "").Trim();
                if (string.IsNullOrWhiteSpace(lot.Ccir)) lot.Ccir = (info.Ccir ?? "").Trim();
                if (string.IsNullOrWhiteSpace(lot.Car)) lot.Car = (info.Car ?? "").Trim();
            }
        }
        LotDataVersion = 2;
    }

    /// <summary>Fase ativa (cria a Fase 0 e migra dados antigos quando necessário).</summary>
    [JsonIgnore]
    public FaseRecord Fase
    {
        get
        {
            if (Fases.Count == 0)
            {
                var f0 = new FaseRecord { Numero = 0, Nome = "Situação atual", Situacao = Info?.Situacao ?? "" };
                if (LegacyVertices is { Count: > 0 }) f0.Vertices = LegacyVertices;
                if (LegacyQuadraCounters is { Count: > 0 }) f0.QuadraVertexCounters = LegacyQuadraCounters;
                Fases.Add(f0);
                ActiveFaseId = f0.Id;
            }
            LegacyVertices = null;
            LegacyQuadraCounters = null;
            var f = Fases.FirstOrDefault(x => x.Id == ActiveFaseId);
            if (f is null)
            {
                f = Fases.OrderBy(x => x.Numero).First();
                ActiveFaseId = f.Id;
            }
            // 1.12: proprietários, matrícula, endereço, inscrição, CCIR e CAR passam dos Dados do Imóvel para os lotes.
            MigrateLotData();
            // 1.11: a situação é só de cada fase (saiu dos Dados do Imóvel): a fase sem situação recebe a que estava no imóvel.
            foreach (var x in Fases) if (string.IsNullOrWhiteSpace(x.Situacao) && !string.IsNullOrWhiteSpace(Info?.Situacao)) x.Situacao = Info!.Situacao;
            // Lotes e operações sem fase (dados antigos ou recém-criados) pertencem à fase ativa.
            foreach (var l in Lots) if (string.IsNullOrEmpty(l.FaseId)) l.FaseId = f.Id;
            foreach (var o in Operations) if (string.IsNullOrEmpty(o.FaseId)) o.FaseId = f.Id;
            return f;
        }
    }

    public FaseRecord? FindFase(string? id) => string.IsNullOrEmpty(id) ? null : Fases.FirstOrDefault(f => f.Id == id);

    /// <summary>Registro de vértices da fase ativa.</summary>
    [JsonIgnore]
    public List<VertexRecord> Vertices => Fase.Vertices;

    /// <summary>Próximo número de vértice em cada quadra (fase ativa).</summary>
    [JsonIgnore]
    public Dictionary<string, int> QuadraVertexCounters => Fase.QuadraVertexCounters;

    /// <summary>Lotes da fase ativa (ativos e arquivados).</summary>
    [JsonIgnore]
    public IEnumerable<LotRecord> PhaseLots { get { var id = Fase.Id; return Lots.Where(l => l.FaseId == id); } }

    /// <summary>Lotes ativos da fase ativa.</summary>
    [JsonIgnore]
    public IEnumerable<LotRecord> ActiveLots => PhaseLots.Where(l => l.Status == LotStatus.Ativo);

    /// <summary>Operações da fase ativa.</summary>
    [JsonIgnore]
    public IEnumerable<OperationRecord> PhaseOperations { get { var id = Fase.Id; return Operations.Where(o => o.FaseId == id); } }

    /// <summary>Situação do processo na fase ativa (ou a dos dados do imóvel).</summary>
    [JsonIgnore]
    public string Situacao => string.IsNullOrWhiteSpace(Fase.Situacao) ? Info?.Situacao ?? "" : Fase.Situacao;

    public LotRecord? FindLot(string id) => Lots.FirstOrDefault(l => l.Id == id);

    public string NextLotName(string prefix = "Lote")
    {
        int max = 0;
        foreach (var l in PhaseLots)
        {
            var n = l.Numero;
            if (int.TryParse(n, out int k)) max = Math.Max(max, k);
        }
        return (max + 1).ToString("00");
    }
}
