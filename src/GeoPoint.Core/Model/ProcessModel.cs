using System.Text.Json.Serialization;

namespace GeoPoint.Core.Model;

// Dados dos processos (1.18): procedimento de cada fase, lista de documentos, dados do título, marcos, servidão, direito de
// superfície, condomínio, REURB, descaracterização, loteamento, cadeia de titularidade, validade de documentos e registro de
// alterações. Tudo é aditivo: projetos antigos abrem com as listas vazias.

/// <summary>Item da lista de documentos do processo (entregue/conferido, data e observação).</summary>
public sealed class ChecklistState
{
    public bool Feito { get; set; }
    public DateTime? Data { get; set; }
    public string Observacao { get; set; } = "";
}

/// <summary>Aprovação do parcelamento pela prefeitura (loteamento, desmembramento, condomínio de lotes, reloteamento, REURB).</summary>
public sealed class AprovacaoRecord
{
    public string Orgao { get; set; } = "";
    /// <summary>Ato de aprovação: "Decreto", "Lei", "Alvará", "Certidão de aprovação", "Portaria"...</summary>
    public string Ato { get; set; } = "";
    public string Numero { get; set; } = "";
    public DateTime? Data { get; set; }
    /// <summary>Processo administrativo na prefeitura.</summary>
    public string Processo { get; set; } = "";
    /// <summary>Prazo para executar as obras de infraestrutura (texto: "4 anos", "cronograma anexo").</summary>
    public string PrazoObras { get; set; } = "";
    public bool IsEmpty => string.IsNullOrWhiteSpace(Ato) && string.IsNullOrWhiteSpace(Numero) && Data is null && string.IsNullOrWhiteSpace(Orgao);
}

/// <summary>Loteamento de acesso controlado (Lei 6.766/79, art. 2º, § 8º, incluído pela Lei 13.465/2017).</summary>
public sealed class AcessoControladoRecord
{
    /// <summary>Associação de moradores/proprietários responsável pelo controle.</summary>
    public string Associacao { get; set; } = "";
    public string AssociacaoDocumento { get; set; } = "";
    /// <summary>Ato do município que regula o controle de acesso (lei/decreto de permissão de uso das vias).</summary>
    public string AtoPermissao { get; set; } = "";
    public DateTime? DataAto { get; set; }
    /// <summary>Pontos de controle de acesso (portarias), em texto.</summary>
    public string Portarias { get; set; } = "";
}

/// <summary>Evento do histórico do imóvel (descaracterização, cadeia de atos).</summary>
public sealed class HistoricoEntry
{
    public DateTime? Data { get; set; }
    public string Evento { get; set; } = "";
    public string Documento { get; set; } = "";
}

/// <summary>Descaracterização de imóvel rural para urbano (INCRA, prefeitura e cartório).</summary>
public sealed class DescaracterizacaoRecord
{
    /// <summary>Lei municipal que incluiu a área no perímetro urbano ou de expansão urbana.</summary>
    public string LeiPerimetro { get; set; } = "";
    public DateTime? DataLeiPerimetro { get; set; }
    /// <summary>Código do imóvel no SNCR/INCRA (CCIR).</summary>
    public string CodigoSncr { get; set; } = "";
    /// <summary>NIRF (cadastro da Receita Federal – ITR).</summary>
    public string Nirf { get; set; } = "";
    /// <summary>Inscrição imobiliária municipal (IPTU) após a descaracterização.</summary>
    public string InscricaoIptu { get; set; } = "";
    /// <summary>Protocolo/ofício de atualização cadastral no INCRA.</summary>
    public string ProtocoloIncra { get; set; } = "";
    public DateTime? DataAtualizacaoIncra { get; set; }
    /// <summary>Averbação da descaracterização na matrícula.</summary>
    public string Averbacao { get; set; } = "";
    public DateTime? DataAverbacao { get; set; }
    public List<HistoricoEntry> Historico { get; set; } = new();

    [JsonIgnore]
    public bool Concluida => DataAverbacao is not null || !string.IsNullOrWhiteSpace(Averbacao);
}

/// <summary>Modalidade da REURB (Lei 13.465/2017, art. 13).</summary>
public enum ReurbModalidade
{
    /// <summary>REURB-S: interesse social (população de baixa renda).</summary>
    Social = 0,
    /// <summary>REURB-E: interesse específico.</summary>
    Especifico = 1,
}

/// <summary>Dados do núcleo urbano informal (REURB).</summary>
public sealed class ReurbRecord
{
    public ReurbModalidade Modalidade { get; set; } = ReurbModalidade.Social;
    public string Nucleo { get; set; } = "";
    /// <summary>Legitimado que requereu (Município, associação, ocupantes…).</summary>
    public string Legitimado { get; set; } = "";
    /// <summary>Instrumento de titulação: "Legitimação fundiária", "Legitimação de posse", "Compra e venda"…</summary>
    public string Instrumento { get; set; } = "Legitimação fundiária";
    /// <summary>Processo administrativo da REURB no município.</summary>
    public string Processo { get; set; } = "";
    /// <summary>Data da instauração da REURB.</summary>
    public DateTime? DataInstauracao { get; set; }
    /// <summary>Número/data da CRF (Certidão de Regularização Fundiária) quando emitida.</summary>
    public string Crf { get; set; } = "";
    public DateTime? DataCrf { get; set; }
}

/// <summary>Ocupante de uma unidade (REURB): qualificação para a lista de ocupantes da CRF.</summary>
public sealed class OccupantRecord
{
    public string Nome { get; set; } = "";
    public string Documento { get; set; } = "";
    public string Nacionalidade { get; set; } = "brasileira";
    public string EstadoCivil { get; set; } = "";
    public string Profissao { get; set; } = "";
    /// <summary>Cônjuge ou companheiro(a) – na REURB o título sai em nome do casal (Lei 13.465/2017, art. 10, XI).</summary>
    public string Conjuge { get; set; } = "";
    public string ConjugeDocumento { get; set; } = "";
    /// <summary>Início da posse (comprovado).</summary>
    public DateTime? InicioPosse { get; set; }
    public string Uso { get; set; } = "Residencial";
}

/// <summary>Medidas do título (matrícula/transcrição) para comparar com o levantamento (retificação).</summary>
public sealed class TitleRecord
{
    public double? Frente { get; set; }
    public double? Fundos { get; set; }
    public double? LateralDireita { get; set; }
    public double? LateralEsquerda { get; set; }
    /// <summary>Descrição do imóvel como consta no título (texto da matrícula).</summary>
    public string Descricao { get; set; } = "";
    /// <summary>Confrontações citadas no título.</summary>
    public string Confrontacoes { get; set; } = "";
    public bool IsEmpty => Frente is null && Fundos is null && LateralDireita is null && LateralEsquerda is null &&
                           string.IsNullOrWhiteSpace(Descricao) && string.IsNullOrWhiteSpace(Confrontacoes);
}

/// <summary>Ato da cadeia de titularidade (registros e averbações da matrícula).</summary>
public sealed class TitularidadeEntry
{
    public DateTime? Data { get; set; }
    public string Matricula { get; set; } = "";
    /// <summary>Ato na matrícula: "R-1", "Av-2", "Transcrição 1.234"...</summary>
    public string Ato { get; set; } = "";
    public string Titular { get; set; } = "";
    public string Documento { get; set; } = "";
    /// <summary>Natureza do ato: compra e venda, herança, doação, abertura de matrícula...</summary>
    public string Descricao { get; set; } = "";
}

/// <summary>Documento com validade (CCIR, CAR, certidões, ART…), para os avisos de vencimento.</summary>
public sealed class CertidaoRecord
{
    public string Tipo { get; set; } = "";
    public string Numero { get; set; } = "";
    public DateTime? Emissao { get; set; }
    public DateTime? Validade { get; set; }
    public string Observacao { get; set; } = "";
}

/// <summary>Tipo de vértice do INCRA (Manual Técnico de Limites e Confrontações, 2ª ed.).</summary>
public static class VertexTypes
{
    /// <summary>M = marco (materializado); P = ponto (sem marco, ex.: cerca); V = virtual (não materializado nem levantado em campo).</summary>
    public static readonly string[] All = { "M", "P", "V" };
    public static string Label(string t) => t switch { "M" => "M – marco", "P" => "P – ponto", "V" => "V – virtual", _ => t };
}

/// <summary>Situação física do marco (demarcação/aviventação).</summary>
public enum MarcoSituacao { Existente = 0, Implantado = 1, Aviventado = 2, AImplantar = 3 }

/// <summary>Dados de um vértice para demarcação e georreferenciamento (código, tipo, método e precisões).</summary>
public sealed class MarcoRecord
{
    /// <summary>"M", "P" ou "V" (vazio = ainda não definido).</summary>
    public string Tipo { get; set; } = "";
    /// <summary>Código do vértice (ex.: ABCD-M-0001). Vazio = gerado pelo código do credenciado e pela sequência.</summary>
    public string Codigo { get; set; } = "";
    /// <summary>Método de posicionamento (PG1…PG9, PT1…PT8, PA1…PA3, PS1…PS4, PB1, PB2).</summary>
    public string Metodo { get; set; } = "";
    /// <summary>Desvios-padrão (m) em longitude/E, latitude/N e altura.</summary>
    public double? SigmaE { get; set; }
    public double? SigmaN { get; set; }
    public double? SigmaH { get; set; }
    /// <summary>Descrição do marco ("marco de concreto", "piquete de madeira", "pino de aço"…).</summary>
    public string Descricao { get; set; } = "";
    public MarcoSituacao Situacao { get; set; } = MarcoSituacao.Existente;

    public bool IsEmpty => string.IsNullOrWhiteSpace(Tipo) && string.IsNullOrWhiteSpace(Codigo) && string.IsNullOrWhiteSpace(Metodo) &&
                           SigmaE is null && SigmaN is null && SigmaH is null && string.IsNullOrWhiteSpace(Descricao) && Situacao == MarcoSituacao.Existente;

    public MarcoRecord Clone() => (MarcoRecord)MemberwiseClone();
}

/// <summary>Dados do serviço de georreferenciamento (certificação SIGEF, quadro do memorial e da planta).</summary>
public sealed class GeorefInfo
{
    /// <summary>"Particular" ou "Contrato com Administração Pública".</summary>
    public string NaturezaServico { get; set; } = "Particular";
    /// <summary>"Física" ou "Jurídica".</summary>
    public string TipoPessoa { get; set; } = "Física";
    /// <summary>"Imóvel Registrado", "Área Titulada não Registrada" ou "Área não Titulada".</summary>
    public string Situacao { get; set; } = "Imóvel Registrado";
    /// <summary>Natureza da área no SIGEF (Particular, Perímetro Urbano…).</summary>
    public string NaturezaArea { get; set; } = "Particular";
    /// <summary>Código do imóvel no SNCR/INCRA.</summary>
    public string CodigoSncr { get; set; } = "";
    /// <summary>Código Nacional de Serventia do cartório (CNS).</summary>
    public string Cns { get; set; } = "";
    public string Equipamento { get; set; } = "";
    /// <summary>Base/estação de referência (RBMC, marco SAT, base própria rastreada…).</summary>
    public string BaseReferencia { get; set; } = "";
    public string Metodologia { get; set; } = "";
    public DateTime? DataLevantamento { get; set; }
    /// <summary>Altura dos vértices quando o levantamento não informa: altitude da referência.</summary>
    public bool UsarAltitudeReferencia { get; set; } = true;
}

/// <summary>Procedimento da fase e o que foi conferido/entregue.</summary>
public sealed class ProcessRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FaseId { get; set; } = "";
    /// <summary>Chave do procedimento em <see cref="GeoPoint.Core.Processes.ProcedureCatalog"/>.</summary>
    public string ProcedureKey { get; set; } = "";
    public Dictionary<string, ChecklistState> Checklist { get; set; } = new();
    /// <summary>Protocolo no cartório/prefeitura/INCRA.</summary>
    public string Protocolo { get; set; } = "";
    public DateTime? DataProtocolo { get; set; }
    public string Observacoes { get; set; } = "";
    public AprovacaoRecord Aprovacao { get; set; } = new();
    public AcessoControladoRecord AcessoControlado { get; set; } = new();
    public DescaracterizacaoRecord Descaracterizacao { get; set; } = new();
    public ReurbRecord Reurb { get; set; } = new();
    /// <summary>Retificação: as divisas que não mudam dispensam a anuência (os confrontantes delas não precisam assinar).</summary>
    public bool AnuenciaSoDivisasAfetadas { get; set; } = true;
    /// <summary>Retificação: incluir o quadro de anuência dos confrontantes no próprio memorial.</summary>
    public bool AnuenciaNoMemorial { get; set; } = true;
    public DateTime Created { get; set; } = DateTime.Now;
}

/// <summary>Finalidade da servidão.</summary>
public static class ServidaoFinalidades
{
    public static readonly string[] All =
    {
        "Passagem de pedestres e veículos", "Passagem de pedestres", "Rede de água", "Rede de esgoto", "Drenagem de águas pluviais",
        "Rede de energia elétrica", "Rede de gás", "Rede de telecomunicações", "Outra",
    };
}

/// <summary>Servidão: faixa (lote de uso Servidão desenhado) sobre o prédio serviente, em favor do prédio dominante.</summary>
public sealed class ServidaoRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FaseId { get; set; } = "";
    /// <summary>Faixa da servidão: lote do projeto com uso Servidão.</summary>
    public string FaixaLotId { get; set; } = "";
    /// <summary>Prédio serviente (o que suporta a servidão).</summary>
    public string ServienteLotId { get; set; } = "";
    /// <summary>Prédio dominante (o beneficiado): lote do projeto ou texto (imóvel de fora do projeto, concessionária…).</summary>
    public string DominanteLotId { get; set; } = "";
    public string DominanteTexto { get; set; } = "";
    public string Finalidade { get; set; } = "Passagem de pedestres e veículos";
    /// <summary>Largura da faixa (m); null = calculada pela geometria.</summary>
    public double? Largura { get; set; }
    /// <summary>"Perpétua" ou o prazo.</summary>
    public string Prazo { get; set; } = "Perpétua";
    public bool Onerosa { get; set; }
    public string Valor { get; set; } = "";
    public string Observacoes { get; set; } = "";
}

/// <summary>Direito de superfície (Código Civil, arts. 1.369 a 1.377; Estatuto da Cidade, arts. 21 a 24).</summary>
public sealed class SuperficieRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FaseId { get; set; } = "";
    /// <summary>Terreno (lote) do proprietário-concedente.</summary>
    public string LotId { get; set; } = "";
    /// <summary>Parte do terreno objeto da concessão (lote desenhado); vazio = o terreno todo.</summary>
    public string AreaLotId { get; set; } = "";
    public List<OwnerRecord> Superficiarios { get; set; } = new();
    /// <summary>"Determinado" ou "Indeterminado" (o Estatuto da Cidade admite os dois; o Código Civil, só determinado).</summary>
    public string TipoPrazo { get; set; } = "Determinado";
    public string Prazo { get; set; } = "";
    public bool Onerosa { get; set; }
    public string Valor { get; set; } = "";
    /// <summary>Finalidade: construir, plantar, explorar…</summary>
    public string Finalidade { get; set; } = "Construir";
    /// <summary>Encargos e tributos (quem paga), obrigações, destino das acessões ao final.</summary>
    public string Obrigacoes { get; set; } = "";
}

public enum CondominioTipo
{
    /// <summary>Condomínio edilício (casas ou prédio): unidades informadas no quadro (NBR 12721), terreno = um lote.</summary>
    Edilicio = 0,
    /// <summary>Condomínio de lotes: unidades = lotes desenhados com uso Unidade privativa; áreas comuns e vias privadas.</summary>
    Lotes = 1,
}

public enum FracaoCriterio
{
    /// <summary>Proporcional à área privativa (condomínio de lotes: à área do lote privativo).</summary>
    AreaPrivativa = 0,
    /// <summary>Proporcional à área real total (privativa + comum), como no quadro da NBR 12721.</summary>
    AreaRealTotal = 1,
    /// <summary>Informada em cada unidade.</summary>
    Manual = 2,
}

/// <summary>Unidade autônoma de condomínio edilício (casa, apartamento, sala, vaga).</summary>
public sealed class UnitRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Nome { get; set; } = "Unidade 01";
    public string Bloco { get; set; } = "";
    public string Pavimento { get; set; } = "Térreo";
    public string Destinacao { get; set; } = "Residencial";
    public double AreaPrivativa { get; set; }
    /// <summary>Área de terreno de uso exclusivo (quintal/jardim da casa), quando houver.</summary>
    public double AreaUsoExclusivo { get; set; }
    /// <summary>Área comum construída que cabe à unidade (null = rateada pela área privativa).</summary>
    public double? AreaComum { get; set; }
    /// <summary>Fração ideal (0–1) quando o critério é manual.</summary>
    public double? Fracao { get; set; }
}

/// <summary>Instituição de condomínio (edilício ou de lotes) sobre um terreno.</summary>
public sealed class CondominioRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string FaseId { get; set; } = "";
    public CondominioTipo Tipo { get; set; } = CondominioTipo.Edilicio;
    public string Denominacao { get; set; } = "Condomínio";
    /// <summary>Terreno (lote/gleba) do condomínio.</summary>
    public string TerrenoLotId { get; set; } = "";
    /// <summary>Área comum construída total (edilício), rateada entre as unidades sem área comum informada.</summary>
    public double AreaComumConstruida { get; set; }
    public FracaoCriterio Criterio { get; set; } = FracaoCriterio.AreaRealTotal;
    public List<UnitRecord> Unidades { get; set; } = new();
    public string Observacoes { get; set; } = "";
}

/// <summary>Situação da edificação para a averbação.</summary>
public enum BuildingStatus
{
    /// <summary>Construída, a averbar.</summary>
    AAverbar = 0,
    /// <summary>Já averbada na matrícula.</summary>
    Averbada = 1,
    /// <summary>Em construção (ainda sem habite-se).</summary>
    EmConstrucao = 2,
    /// <summary>A demolir.</summary>
    ADemolir = 3,
    /// <summary>Demolida: averbar a baixa (demolição).</summary>
    Demolida = 4,
}

/// <summary>Registro de alteração do projeto (quem, quando, o quê).</summary>
public sealed class AuditEntry
{
    public DateTime Date { get; set; } = DateTime.Now;
    public string User { get; set; } = "";
    public string Action { get; set; } = "";
    public string Details { get; set; } = "";
}

/// <summary>Situação da via no parcelamento.</summary>
public enum ViaSituacao
{
    /// <summary>Via oficial existente (desmembramento aproveita só estas).</summary>
    Existente = 0,
    /// <summary>Via nova, aberta pelo loteamento (passa ao domínio público com o registro).</summary>
    Projetada = 1,
    /// <summary>Prolongamento/modificação de via existente.</summary>
    Prolongamento = 2,
}
