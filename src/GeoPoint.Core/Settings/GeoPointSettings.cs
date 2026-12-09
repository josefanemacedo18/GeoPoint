using System.Text.Json;
using System.Text.Json.Serialization;
using GeoPoint.Core.Geodesy;
using GeoPoint.Core.Model;
using GeoPoint.Core.Urban;

namespace GeoPoint.Core.Settings;

public enum AzimuthType
{
    /// <summary>Azimute verdadeiro no plano topográfico local (como desenhado no Revit).</summary>
    TrueLocal = 0,
    /// <summary>Azimute plano de quadrícula (UTM).</summary>
    GridUtm = 1,
    /// <summary>Azimute geodésico (elipsoide).</summary>
    Geodesic = 2,
}

public enum DistanceType
{
    /// <summary>Distância horizontal (plano topográfico local – a do desenho).</summary>
    Horizontal = 0,
    /// <summary>Distância plana UTM (com fator de escala).</summary>
    GridUtm = 1,
    /// <summary>Distância geodésica (elipsoide).</summary>
    Geodesic = 2,
}

public enum AreaType
{
    /// <summary>Área no plano topográfico local (a do desenho).</summary>
    Local = 0,
    /// <summary>Área no plano de projeção UTM.</summary>
    Utm = 1,
    /// <summary>As duas.</summary>
    Both = 2,
}

public enum AreaUnit { SquareMeters = 0, Hectares = 1, Both = 2 }

public enum AngleStyle { Azimute = 0, Rumo = 1 }

public enum ZoneLabelStyle
{
    /// <summary>"Fuso 23, hemisfério Sul".</summary>
    FusoHemisferio = 0,
    /// <summary>"Zona 23M".</summary>
    ZonaLetra = 1,
}

public enum StartVertexRule
{
    /// <summary>Início da testada (frente); se não houver, vértice mais ao norte.</summary>
    Testada = 0,
    /// <summary>Vértice mais ao norte (empate: mais a oeste).</summary>
    MaisAoNorte = 1,
    /// <summary>Vértice mais a noroeste.</summary>
    MaisANoroeste = 2,
}

public sealed class RecognitionSettings
{
    public double ToleranceMm { get; set; } = 1.0;
    public double GapSearchMm { get; set; } = 100;
    public double TinyFaceM2 { get; set; } = 0.01;
    /// <summary>Remove vértices intermediários colineares sem encontro de outras linhas.</summary>
    public bool MergeCollinear { get; set; }
    /// <summary>Considerar ilhas internas como furos do lote.</summary>
    public bool IncludeHoles { get; set; }
    public string DefaultQuadra { get; set; } = "";
    public string NamePrefix { get; set; } = "Lote";
}

/// <summary>Nome do confrontante quando ele é um lote do projeto.</summary>
public enum ConfrontanteNome
{
    /// <summary>Só o proprietário (sem número de lote e quadra); sem proprietário informado, o nome do lote.</summary>
    Proprietario = 0,
    /// <summary>Número do lote e quadra.</summary>
    Lote = 1,
    /// <summary>Lote e proprietário: "Lote 03 – Quadra A (Ana Lima Costa)".</summary>
    LoteEProprietario = 2,
}

public sealed class NamingSettings
{
    public string VertexPrefix { get; set; } = "P-";
    public int VertexDigits { get; set; } = 2;
    /// <summary>Numeração dos vértices: projeto inteiro (registro único), por quadra ou por lote.</summary>
    public VertexNumbering Numbering { get; set; } = VertexNumbering.Lote;
    /// <summary>Como escrever o confrontante que é um lote do projeto (padrão: só o proprietário).</summary>
    public ConfrontanteNome ConfrontanteNome { get; set; } = ConfrontanteNome.Proprietario;
    /// <summary>Descrição no sentido horário.</summary>
    public bool Clockwise { get; set; } = true;
    public StartVertexRule StartRule { get; set; } = StartVertexRule.Testada;
}

public sealed class FormatSettings
{
    public int DistanceDecimals { get; set; } = 2;
    public int AreaDecimals { get; set; } = 2;
    public int PlaneCoordDecimals { get; set; } = 3;
    public int GeoSecondsDecimals { get; set; } = 4;
    public int AzimuthSecondsDecimals { get; set; }
    public bool ThousandsSeparator { get; set; } = true;
    public AreaUnit AreaUnit { get; set; } = AreaUnit.SquareMeters;
    public int HectareDecimals { get; set; } = 4;
    public AngleStyle AngleStyle { get; set; } = AngleStyle.Azimute;
    /// <summary>Usar "O" (oeste) em vez de "W".</summary>
    public bool WestAsO { get; set; } = true;
    public ZoneLabelStyle ZoneStyle { get; set; } = ZoneLabelStyle.FusoHemisferio;
    /// <summary>Obsoleto (até a 1.10): substituído por <see cref="CoordFormat"/>.</summary>
    public bool GeoDecimalDegrees { get; set; }
    /// <summary>
    /// Formato das coordenadas em tudo (pranchas, memoriais, planilhas, KML e janelas), igual ao do Google Earth.
    /// Graus/minutos/segundos e as outras formas geográficas usam o sistema geográfico; UTM e MGRS, o UTM.
    /// </summary>
    public GeoPoint.Core.Geodesy.CoordFormat CoordFormat { get; set; } = GeoPoint.Core.Geodesy.CoordFormat.GrausMinutosSegundos;
    /// <summary>Casas decimais dos graus (graus decimais).</summary>
    public int GdDecimals { get; set; } = 6;
    /// <summary>Casas decimais dos segundos (graus, minutos, segundos).</summary>
    public int GmsDecimals { get; set; } = 2;
    /// <summary>Casas decimais dos minutos (graus, minutos decimais).</summary>
    public int GmdDecimals { get; set; } = 3;
    /// <summary>Casas decimais do este e do norte UTM (em metros).</summary>
    public int UtmDecimals { get; set; } = 2;

    /// <summary>Casas decimais do formato.</summary>
    public int DecimalsOf(GeoPoint.Core.Geodesy.CoordFormat f) => f switch
    {
        GeoPoint.Core.Geodesy.CoordFormat.GrausDecimais => GdDecimals,
        GeoPoint.Core.Geodesy.CoordFormat.GrausMinutosDecimais => GmdDecimals,
        GeoPoint.Core.Geodesy.CoordFormat.Utm => UtmDecimals,
        GeoPoint.Core.Geodesy.CoordFormat.Mgrs => 0,
        _ => GmsDecimals,
    };

    public void SetDecimals(GeoPoint.Core.Geodesy.CoordFormat f, int d)
    {
        switch (f)
        {
            case GeoPoint.Core.Geodesy.CoordFormat.GrausDecimais: GdDecimals = d; break;
            case GeoPoint.Core.Geodesy.CoordFormat.GrausMinutosDecimais: GmdDecimals = d; break;
            case GeoPoint.Core.Geodesy.CoordFormat.Utm: UtmDecimals = d; break;
            case GeoPoint.Core.Geodesy.CoordFormat.GrausMinutosSegundos: GmsDecimals = d; break;
        }
    }
}

public sealed class MemorialSettings
{
    /// <summary>Sistemas de coordenadas mostrados no memorial (o primeiro é o principal).</summary>
    public List<CrsDef> CoordinateSystems { get; set; } = new() { CrsDef.Geographic(), CrsDef.Utm() };
    public AzimuthType AzimuthType { get; set; } = AzimuthType.TrueLocal;
    public DistanceType DistanceType { get; set; } = DistanceType.Horizontal;
    public AreaType AreaType { get; set; } = AreaType.Local;
    public bool IncludeVertexTable { get; set; } = true;
    public bool IncludeAltitude { get; set; }
    /// <summary>Inclui o lado do lote na descrição ("pela frente", "pela lateral direita"...).</summary>
    public bool IncludeSide { get; set; } = true;
    /// <summary>Quadro de confrontantes por lado.</summary>
    public bool IncludeConfrontantesTable { get; set; } = true;
    /// <summary>Área edificada (edificações desenhadas) com as distâncias até as divisas.</summary>
    public bool IncludeBuildings { get; set; } = true;
    public string TemplatePath { get; set; } = "";
    public string PhrasesPath { get; set; } = "";
    public bool OneFilePerLot { get; set; }
    public bool OpenAfterGenerate { get; set; } = true;
    public string OutputFolder { get; set; } = "";
    /// <summary>Transversa de Mercator personalizada (RTM/LTM municipal) disponível para o memorial.</summary>
    public CrsDef CustomTm { get; set; } = CrsDef.Rtm(-45);
    /// <summary>Plano Topográfico Local (origem no ponto de referência ou definida pelo município).</summary>
    public CrsDef Ptl { get; set; } = CrsDef.Ptl();
}

public sealed class TechnicianSettings
{
    public string Nome { get; set; } = "";
    public string Profissao { get; set; } = "Arquiteto e Urbanista";
    public string Conselho { get; set; } = "CAU";
    public string Registro { get; set; } = "";
    public string Empresa { get; set; } = "";
    /// <summary>Código do credenciado no INCRA (4 caracteres) – início do código dos vértices (ABCD-M-0001).</summary>
    public string CodigoCredenciado { get; set; } = "";
}

public sealed class AnnotationSettings
{
    public double TextSizeMm { get; set; } = 2.0;
    public double OffsetMm { get; set; } = 1.5;
    public bool Vertices { get; set; } = true;
    public bool Edges { get; set; } = true;
    public bool AreaLabel { get; set; } = true;
    public bool EdgeAzimuth { get; set; } = true;
    /// <summary>
    /// Cotas completas: toda divisa com distância e azimute, por menor que seja (o que não cabe junto da linha vai para um espaço
    /// vazio com linha de chamada). false = compacto: divisa curta só com a distância.
    /// </summary>
    public bool CotasCompletas { get; set; } = true;
    public string Font { get; set; } = "Arial";
    /// <summary>Textos das divisas do lado de fora do lote.</summary>
    public bool TextOutside { get; set; } = true;
    /// <summary>Ponto (círculo preenchido) em cada vértice.</summary>
    public bool VertexDots { get; set; } = true;
    /// <summary>Diâmetro do ponto no papel (mm).</summary>
    public double DotMm { get; set; } = 2.2;
    /// <summary>Fundo opaco nos textos (legíveis sobre hachuras).</summary>
    public bool OpaqueText { get; set; } = true;
    /// <summary>Nome do confrontante e extensão de cada confrontante ao longo da divisa.</summary>
    public bool Confrontantes { get; set; } = true;
    /// <summary>Rótulo do lote com proprietário, matrícula e perímetro.</summary>
    /// <summary>Rótulo do lote: identificação (Lote X – Quadra Y).</summary>
    public bool LabelName { get; set; } = true;
    public bool LabelOwner { get; set; } = true;
    public bool LabelMatricula { get; set; } = true;
    public bool LabelPerimeter { get; set; } = true;
    /// <summary>Rótulo do lote: área.</summary>
    public bool LabelArea { get; set; } = true;
    /// <summary>Chamada com a coordenada do ponto de referência de cada lote (ponto, linha, nome e coordenadas).</summary>
    public bool RefCallout { get; set; } = true;
}

public sealed class StreetSettings
{
    /// <summary>Pista (leito) de meio-fio a meio-fio (m).</summary>
    public double Largura { get; set; } = 7;
    public double Calcada { get; set; } = 2;
    public double RaioEsquina { get; set; } = 2;
    /// <summary>Altura do texto do nome da via no papel (mm).</summary>
    public double NomeMm { get; set; } = 3.0;
}

public sealed class SheetSettings
{
    /// <summary>Carimbo próprio ("Família: Tipo"); vazio = moldura e carimbo A4 desenhados pelo GeoPoint.</summary>
    public string TitleBlock { get; set; } = "";
    public int Scale { get; set; } = 500;
    public string NumberPrefix { get; set; } = "GP";
    public bool SituacaoAtual { get; set; } = true;
    public bool Proposta { get; set; } = true;
    public bool Quadro { get; set; } = true;
    public bool Hachuras { get; set; } = true;
    public bool Anotacoes { get; set; } = true;
    public bool Vias { get; set; } = true;
    public bool IndividualAtual { get; set; }
    public bool IndividualProposta { get; set; } = true;
    /// <summary>Rótulo dos lotes nas pranchas: identificação (Lote X – Quadra Y).</summary>
    public bool RotuloLote { get; set; } = true;
    /// <summary>Rótulo dos lotes nas pranchas: proprietário(s).</summary>
    public bool RotuloProprietario { get; set; } = true;
    /// <summary>Rótulo dos lotes nas pranchas: matrícula.</summary>
    public bool RotuloMatricula { get; set; } = true;
    /// <summary>Rótulo dos lotes nas pranchas: área.</summary>
    public bool RotuloArea { get; set; } = true;
    /// <summary>Rótulo dos lotes nas pranchas: perímetro.</summary>
    public bool RotuloPerimetro { get; set; } = true;
    /// <summary>Colocar cada vista de situação numa prancha (false = só as vistas, sem pranchas).</summary>
    public bool ComPranchas { get; set; } = true;
    /// <summary>Quadro de coordenadas nas pranchas de um lote só.</summary>
    public bool Coordenadas { get; set; } = true;
    /// <summary>0 = retrato, 1 = paisagem (folha A4).</summary>
    public int Orientation { get; set; }
    /// <summary>Escala automática (a menor escala usual em que o desenho cabe na folha).</summary>
    public bool AutoScale { get; set; } = true;
    /// <summary>Vista com o norte verdadeiro para cima.</summary>
    public bool NorteParaCima { get; set; } = true;
    /// <summary>Modelo de prancha (biblioteca de modelos); vazio = padrão.</summary>
    public string Template { get; set; } = "";
    /// <summary>Coordenadas mostradas na prancha (grade, tabela, chamadas e carimbo).</summary>
    public SheetCoordSystem SistemaCoordenadas { get; set; } = SheetCoordSystem.GeograficasSirgas;
}

/// <summary>Sistema de coordenadas das pranchas.</summary>
public enum SheetCoordSystem
{
    /// <summary>Geográficas (latitude/longitude) – SIRGAS 2000 (padrão).</summary>
    GeograficasSirgas = 0,
    /// <summary>UTM – SIRGAS 2000 (fuso do projeto).</summary>
    UtmSirgas = 1,
    /// <summary>O primeiro sistema de coordenadas do memorial (Configurações).</summary>
    Memorial = 2,
}

public sealed class KmlSettings
{
    /// <summary>Quanto de cor tem o preenchimento dos lotes no Google Earth (0,45 = 45% de cor, 55% transparente).</summary>
    public double FillOpacity { get; set; } = 0.45;
    public double LineWidth { get; set; } = 2;
    public bool IncludeVertices { get; set; } = true;
    public bool IncludeEdges { get; set; }
    public bool IncludeArchived { get; set; }
    /// <summary>Um arquivo para cada lote (no Google Earth, cada lote entra separado).</summary>
    public bool OneFilePerLot { get; set; } = true;
}

/// <summary>Leitura de certidões e memoriais: correções de nomes aprendidas.</summary>
public sealed class ReadingSettings
{
    public List<GeoPoint.Core.Documents.LearnedFix> Fixes { get; set; } = new();
    /// <summary>Avisar da qualidade da foto antes do OCR.</summary>
    public bool CheckPhotoQuality { get; set; } = true;
}

public sealed class GeoPointSettings
{
    public int Version { get; set; } = 5;
    public RecognitionSettings Recognition { get; set; } = new();
    public NamingSettings Naming { get; set; } = new();
    public FormatSettings Format { get; set; } = new();
    public MemorialSettings Memorial { get; set; } = new();
    public TechnicianSettings Technician { get; set; } = new();
    public AnnotationSettings Annotation { get; set; } = new();
    public KmlSettings Kml { get; set; } = new();
    public StreetSettings Streets { get; set; } = new();
    public SheetSettings Sheets { get; set; } = new();
    public ReadingSettings Reading { get; set; } = new();
    public List<RuleProfile> RuleProfiles { get; set; } = RuleProfile.Defaults();
    public string DefaultRuleProfile { get; set; } = "Lei 6.766/79 (mínimos federais)";
    public string LastExportFolder { get; set; } = "";
    /// <summary>Textos dos documentos dos processos alterados pelo usuário (chave → texto); os demais usam o padrão.</summary>
    public Dictionary<string, string> ProcessTexts { get; set; } = new();
    /// <summary>Gravar área e perímetro dos lotes em parâmetros compartilhados do Revit (nas linhas de propriedade e hachuras).</summary>
    public bool WriteSharedParameters { get; set; }
    /// <summary>Dias de antecedência para avisar o vencimento de documentos.</summary>
    public int ValidityWarningDays { get; set; } = 15;

    public RuleProfile? FindProfile(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) name = DefaultRuleProfile;
        return RuleProfiles.FirstOrDefault(p => p.Name == name) ?? RuleProfiles.FirstOrDefault();
    }

    public GeoPointSettings Clone() => SettingsStore.Deserialize(SettingsStore.Serialize(this)) ?? new GeoPointSettings();

    /// <summary>
    /// Sistema das coordenadas de todos os documentos (prancha, memorial, anuência, planilha): o principal do memorial, que segue o
    /// formato escolhido (<see cref="FormatSettings.CoordFormat"/>). Prancha e memorial usam o mesmo – o texto de cada vértice é igual.
    /// </summary>
    public CrsDef DocumentCrs() => Memorial.CoordinateSystems.FirstOrDefault() ?? (GeoText.IsGeographic(Format.CoordFormat) ? CrsDef.Geographic() : CrsDef.Utm());

    /// <summary>Sistema das coordenadas das pranchas: o mesmo dos memoriais.</summary>
    public CrsDef SheetCrs() => DocumentCrs();

    /// <summary>
    /// Põe como sistema principal o do formato escolhido: geográficas SIRGAS 2000 (graus decimais, GMS, GMD) ou UTM SIRGAS 2000
    /// (UTM, MGRS). Os demais sistemas do memorial continuam como colunas extras.
    /// </summary>
    public void SyncPrimaryWithFormat()
    {
        var list = Memorial.CoordinateSystems;
        var want = GeoText.IsGeographic(Format.CoordFormat) ? CrsKind.Geographic : CrsKind.Utm;
        if (list.Count > 0 && list[0].Kind == want && list[0].Datum == DatumId.Sirgas2000) return;
        int i = list.FindIndex(d => d.Kind == want && d.Datum == DatumId.Sirgas2000);
        var def = i >= 0 ? list[i] : want == CrsKind.Geographic ? CrsDef.Geographic() : CrsDef.Utm();
        if (i >= 0) list.RemoveAt(i);
        list.Insert(0, def);
    }

    /// <summary>Formato que acompanha um sistema principal escolhido no memorial (geográficas ou UTM SIRGAS 2000).</summary>
    public void SyncFormatWithPrimary()
    {
        var p = Memorial.CoordinateSystems.FirstOrDefault();
        if (p is null || p.Datum != DatumId.Sirgas2000) return;
        if (p.Kind == CrsKind.Geographic && !GeoText.IsGeographic(Format.CoordFormat)) Format.CoordFormat = CoordFormat.GrausMinutosSegundos;
        else if (p.Kind == CrsKind.Utm && GeoText.IsGeographic(Format.CoordFormat)) Format.CoordFormat = CoordFormat.Utm;
    }
}

public static class JsonOptions
{
    public static readonly JsonSerializerOptions Default = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
            DefaultIgnoreCondition = JsonIgnoreCondition.Never,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }

    /// <summary>JSON compacto (para armazenamento no modelo).</summary>
    public static readonly JsonSerializerOptions Compact = new(Default) { WriteIndented = false };
}

public static class SettingsStore
{
    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GeoPoint");

    public static string DefaultPath => Path.Combine(DefaultFolder, "configuracoes.json");

    public static string Serialize(GeoPointSettings s) => JsonSerializer.Serialize(s, JsonOptions.Default);

    public static GeoPointSettings? Deserialize(string json)
    {
        try { return JsonSerializer.Deserialize<GeoPointSettings>(json, JsonOptions.Default); }
        catch { return null; }
    }

    /// <summary>Carrega configurações; se o arquivo estiver corrompido, guarda uma cópia e usa os padrões.</summary>
    public static GeoPointSettings Load(string? path = null)
    {
        path ??= DefaultPath;
        try
        {
            if (!File.Exists(path)) return Normalize(new GeoPointSettings());
            var json = File.ReadAllText(path);
            var s = Deserialize(json);
            if (s is null)
            {
                try { File.Copy(path, path + ".corrompido-" + DateTime.Now.ToString("yyyyMMddHHmmss"), true); } catch { }
                return Normalize(new GeoPointSettings());
            }
            s = Normalize(s);
            // Configurações de versões com o croqui de satélite (fornecedor, chave do Google): saem do arquivo.
            if (json.Contains("\"Imagery\"", StringComparison.OrdinalIgnoreCase))
            {
                try { Save(s, path); } catch { }
            }
            return s;
        }
        catch
        {
            return Normalize(new GeoPointSettings());
        }
    }

    public static void Save(GeoPointSettings s, string? path = null)
    {
        path ??= DefaultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, Serialize(s));
        File.Move(tmp, path, true);
    }

    private static GeoPointSettings Normalize(GeoPointSettings s)
    {
        s.Recognition ??= new();
        s.Naming ??= new();
        s.Format ??= new();
        s.Memorial ??= new();
        s.Technician ??= new();
        s.Annotation ??= new();
        s.Kml ??= new();
        s.Streets ??= new();
        s.Sheets ??= new();
        s.Reading ??= new();
        s.Reading.Fixes ??= new();
        s.Streets.Largura = Math.Clamp(s.Streets.Largura, 1, 200);
        s.Streets.Calcada = Math.Clamp(s.Streets.Calcada, 0, 50);
        s.Streets.RaioEsquina = Math.Clamp(s.Streets.RaioEsquina, 0, 50);
        s.Streets.NomeMm = Math.Clamp(s.Streets.NomeMm, 0.5, 20);
        s.Sheets.Scale = Math.Clamp(s.Sheets.Scale, 1, 100000);
        // Versão 2: pontos dos vértices maiores (1,2 → 2,2 mm), mais visíveis.
        if (s.Version < 2)
        {
            if (s.Annotation.DotMm <= 1.21) s.Annotation.DotMm = 2.2;
            s.Version = 2;
        }
        // Versão 3: numeração própria de cada lote, vias 2 m + 7 m com esquina de 2 m.
        if (s.Version < 3)
        {
            s.Naming.Numbering = VertexNumbering.Lote;
            if (Math.Abs(s.Streets.Largura - 12) < 1e-9) s.Streets.Largura = 7;
            if (Math.Abs(s.Streets.Calcada - 2.5) < 1e-9) s.Streets.Calcada = 2;
            if (Math.Abs(s.Streets.RaioEsquina - 3) < 1e-9) s.Streets.RaioEsquina = 2;
            s.Version = 3;
        }
        // Versão 4: preenchimento dos lotes no Google Earth com 45% de cor (antes 35%).
        if (s.Version < 4)
        {
            if (Math.Abs(s.Kml.FillOpacity - 0.35) < 1e-9) s.Kml.FillOpacity = 0.45;
            s.Version = 4;
        }
        s.Memorial.CoordinateSystems ??= new();
        // Versão 5: formatos do Google Earth (padrão graus, minutos, segundos com 2 casas) em todos os documentos; o sistema
        // principal do memorial (o mesmo da prancha) segue o formato.
        if (s.Version < 5)
        {
            s.Format.CoordFormat = CoordFormat.GrausMinutosSegundos;
            s.Format.GdDecimals = 6; s.Format.GmsDecimals = 2; s.Format.GmdDecimals = 3; s.Format.UtmDecimals = 2;
            s.SyncPrimaryWithFormat();
            s.Version = 5;
        }
        s.Annotation.DotMm = Math.Clamp(s.Annotation.DotMm, 0.2, 10);
        s.RuleProfiles ??= RuleProfile.Defaults();
        if (s.RuleProfiles.Count == 0) s.RuleProfiles = RuleProfile.Defaults();
        s.Memorial.CoordinateSystems ??= new();
        s.Memorial.CustomTm ??= CrsDef.Rtm(-45);
        s.Memorial.CustomTm.Kind = CrsKind.CustomTm;
        s.Memorial.Ptl ??= CrsDef.Ptl();
        s.Memorial.Ptl.Kind = CrsKind.LocalTopographic;
        if (s.Memorial.CustomTm.CustomK0 <= 0 || s.Memorial.CustomTm.CustomK0 > 2) s.Memorial.CustomTm.CustomK0 = 0.999995;
        if (s.Memorial.CoordinateSystems.Count == 0) s.Memorial.CoordinateSystems.Add(CrsDef.Utm());
        s.Recognition.ToleranceMm = Math.Clamp(s.Recognition.ToleranceMm, 0.01, 100);
        s.Recognition.GapSearchMm = Math.Clamp(s.Recognition.GapSearchMm, 0, 10000);
        s.Naming.VertexDigits = Math.Clamp(s.Naming.VertexDigits, 1, 5);
        s.Format.DistanceDecimals = Math.Clamp(s.Format.DistanceDecimals, 0, 6);
        s.Format.AreaDecimals = Math.Clamp(s.Format.AreaDecimals, 0, 6);
        s.Format.PlaneCoordDecimals = Math.Clamp(s.Format.PlaneCoordDecimals, 0, 6);
        s.Format.GeoSecondsDecimals = Math.Clamp(s.Format.GeoSecondsDecimals, 0, 6);
        s.Format.GdDecimals = Math.Clamp(s.Format.GdDecimals, 0, 9);
        s.Format.GmsDecimals = Math.Clamp(s.Format.GmsDecimals, 0, 5);
        s.Format.GmdDecimals = Math.Clamp(s.Format.GmdDecimals, 0, 7);
        s.Format.UtmDecimals = Math.Clamp(s.Format.UtmDecimals, 0, 4);
        s.Format.AzimuthSecondsDecimals = Math.Clamp(s.Format.AzimuthSecondsDecimals, 0, 4);
        s.Format.HectareDecimals = Math.Clamp(s.Format.HectareDecimals, 0, 8);
        s.Annotation.TextSizeMm = Math.Clamp(s.Annotation.TextSizeMm, 0.5, 20);
        s.Annotation.OffsetMm = Math.Clamp(s.Annotation.OffsetMm, 0, 50);
        s.Kml.FillOpacity = Math.Clamp(s.Kml.FillOpacity, 0, 1);
        s.Kml.LineWidth = Math.Clamp(s.Kml.LineWidth, 0.5, 20);
        return s;
    }
}
