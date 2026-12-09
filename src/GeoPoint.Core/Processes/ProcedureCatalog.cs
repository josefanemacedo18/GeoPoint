using GeoPoint.Core.Model;

namespace GeoPoint.Core.Processes;

/// <summary>O que o procedimento usa no GeoPoint (abas da janela Processo, validações e documentos).</summary>
[Flags]
public enum ProcFeature
{
    None = 0,
    /// <summary>Operação de divisão/junção (Corte, União).</summary>
    Operacao = 1,
    /// <summary>Comparativo com o título (retificação).</summary>
    Titulo = 2,
    /// <summary>Marcos e códigos de vértice (demarcação, georreferenciamento).</summary>
    Marcos = 4,
    /// <summary>Dados do georreferenciamento (método, precisão, RT).</summary>
    Georref = 8,
    /// <summary>Planilha ODS do SIGEF.</summary>
    Sigef = 16,
    Averbacao = 32,
    Condominio = 64,
    Servidao = 128,
    Superficie = 256,
    /// <summary>Aprovação do parcelamento (decreto/lei/alvará).</summary>
    Aprovacao = 512,
    /// <summary>Vias novas (sistema viário projetado).</summary>
    ViasNovas = 1024,
    AcessoControlado = 2048,
    Descaracterizacao = 4096,
    Reurb = 8192,
    /// <summary>Situação anterior e nova em fases (reloteamento).</summary>
    Fases = 16384,
    /// <summary>Anuência dos confrontantes.</summary>
    Anuencia = 32768,
    /// <summary>Testada em via existente (desmembramento: sem abrir ruas).</summary>
    ViaExistente = 65536,
    /// <summary>Lotes contíguos do mesmo proprietário (remembramento).</summary>
    Contiguidade = 131072,
}

/// <summary>Item da lista de documentos do procedimento.</summary>
public sealed record ChecklistItem(string Key, string Texto, string Onde = "");

/// <summary>Definição de um procedimento (o que é, base legal, documentos, saídas do GeoPoint).</summary>
public sealed class ProcedureDef
{
    public string Key { get; init; } = "";
    public string Nome { get; init; } = "";
    /// <summary>"Lote" ou "Gleba".</summary>
    public string Escala { get; init; } = "Lote";
    public string Grupo { get; init; } = "";
    public string Descricao { get; init; } = "";
    public string BaseLegal { get; init; } = "";
    /// <summary>Operação de cálculo usada (null = sem operação).</summary>
    public OperationType? Operacao { get; init; }
    /// <summary>Nome do procedimento na operação (ProcedureNames).</summary>
    public string NomeOperacao { get; init; } = "";
    public ProcFeature Features { get; init; }
    public IReadOnlyList<ChecklistItem> Documentos { get; init; } = Array.Empty<ChecklistItem>();
    /// <summary>O que o GeoPoint gera para este procedimento.</summary>
    public IReadOnlyList<string> Saidas { get; init; } = Array.Empty<string>();

    public bool Has(ProcFeature f) => (Features & f) == f;
    public string Label => $"{Nome} ({Escala.ToLowerInvariant()})";
    public override string ToString() => Label;
}

/// <summary>
/// Catálogo dos procedimentos de lotes e glebas. As listas de documentos são de conferência: as exigências mudam de um cartório e de
/// uma prefeitura para outra – confira sempre com o órgão antes de protocolar.
/// </summary>
public static class ProcedureCatalog
{
    private const string Lote = "Lote", Gleba = "Gleba";
    private const string G1 = "Divisão e junção (lote)", G2 = "Correções físicas e documentais (lote)", G3 = "Ocupação e regime jurídico (lote)";
    private const string G4 = "Parcelamento da gleba", G5 = "Reorganização e junção de glebas", G6 = "Mudança de regime e regularização fundiária";
    private const string G7 = "Precisão técnica e limites da gleba";

    // Documentos comuns.
    private static ChecklistItem Req(string o = "Cartório de Registro de Imóveis") => new("requerimento", "Requerimento assinado pelo(s) proprietário(s), com firma reconhecida", o);
    private static readonly ChecklistItem Matricula = new("matricula", "Certidão de inteiro teor da matrícula atualizada", "Cartório de Registro de Imóveis");
    private static readonly ChecklistItem Docs = new("docs_proprietarios", "Documentos pessoais dos proprietários (RG/CPF, certidão de casamento; contrato social se PJ)");
    private static readonly ChecklistItem Art = new("art_rrt", "ART/RRT do responsável técnico, quitada", "CREA/CAU");
    private static readonly ChecklistItem Planta = new("planta", "Planta assinada pelo responsável técnico e pelo(s) proprietário(s)");
    private static readonly ChecklistItem Memorial = new("memorial", "Memorial descritivo assinado pelo responsável técnico e pelo(s) proprietário(s)");
    private static readonly ChecklistItem Iptu = new("iptu", "Certidão negativa de débitos municipais (IPTU) / cadastro imobiliário", "Prefeitura");
    private static readonly ChecklistItem AprovPref = new("aprovacao_prefeitura", "Aprovação da prefeitura (planta e memorial carimbados / certidão de aprovação)", "Prefeitura");
    private static readonly ChecklistItem Anuencia = new("anuencia", "Anuência dos confrontantes (na planta, no memorial ou em carta)", "Confrontantes");
    private static readonly ChecklistItem Ccir = new("ccir", "CCIR quitado do exercício", "INCRA");
    private static readonly ChecklistItem Itr = new("itr", "Certidão negativa de débitos do ITR (últimos 5 exercícios)", "Receita Federal");
    private static readonly ChecklistItem Car = new("car", "Recibo de inscrição no CAR", "SICAR");
    private static readonly ChecklistItem Sigef = new("sigef", "Certificação no SIGEF (planilha ODS, memorial e planta do SIGEF)", "INCRA/SIGEF");

    public static IReadOnlyList<ProcedureDef> All { get; } = new List<ProcedureDef>
    {
        // ------------------------------------------------------------------ lote
        new()
        {
            Key = "desdobro", Nome = "Desdobro", Escala = Lote, Grupo = G1,
            Descricao = "Divisão de um lote já existente em dois ou mais lotes menores, respeitando a área e a frente mínimas da prefeitura.",
            BaseLegal = "Lei 6.766/79 (art. 4º, II – mínimos federais) e lei municipal de uso e ocupação do solo; Lei 6.015/73.",
            Operacao = OperationType.Desmembramento, NomeOperacao = "Desdobro",
            Features = ProcFeature.Operacao | ProcFeature.Anuencia | ProcFeature.ViaExistente,
            Documentos = new[] { Req("Prefeitura e Cartório"), Matricula, Docs, AprovPref, Planta, Memorial, Art, Iptu },
            Saidas = new[] { "Memorial do desdobro (geral e de cada lote)", "Pranchas situação atual e proposta", "Quadro de áreas com área e testada mínimas" },
        },
        new()
        {
            Key = "remembramento", Nome = "Remembramento / Unificação", Escala = Lote, Grupo = G1,
            Descricao = "Junção de dois ou mais lotes vizinhos do mesmo proprietário para formar um único lote maior.",
            BaseLegal = "Lei 6.015/73, arts. 234 e 235 (unificação de imóveis contíguos do mesmo proprietário); legislação municipal.",
            Operacao = OperationType.Remembramento, NomeOperacao = "Remembramento",
            Features = ProcFeature.Operacao | ProcFeature.Contiguidade,
            Documentos = new[] { Req("Prefeitura e Cartório"), new("matriculas", "Certidões das matrículas de todos os lotes a unir", "Cartório de Registro de Imóveis"), Docs, AprovPref, Planta, Memorial, Art, Iptu },
            Saidas = new[] { "Memorial do lote unificado", "Pranchas situação atual e proposta", "Verificação de contiguidade e de mesmo proprietário" },
        },
        new()
        {
            Key = "retificacao", Nome = "Retificação de área", Escala = Lote, Grupo = G2,
            Descricao = "Correção de frente, fundos, laterais ou área na matrícula quando o terreno real não confere com o registro.",
            BaseLegal = "Lei 6.015/73, arts. 212 e 213, II (retificação administrativa no cartório); Provimento CNJ 195/2025 (anuência por planta, memorial ou carta).",
            Features = ProcFeature.Titulo | ProcFeature.Anuencia | ProcFeature.Marcos,
            Documentos = new[]
            {
                Req(), Matricula, Docs, Planta, Memorial, Art,
                new ChecklistItem("anuencia_afetadas", "Anuência dos confrontantes das divisas alteradas (com qualificação e matrícula de cada imóvel confrontante)", "Confrontantes"),
                new ChecklistItem("matriculas_confrontantes", "Matrículas (ou transcrições) dos imóveis confrontantes"),
                Iptu,
            },
            Saidas = new[] { "Memorial de retificação com quadro comparativo título × levantamento", "Anuência só das divisas alteradas", "Carta de anuência de cada confrontante" },
        },
        new()
        {
            Key = "demarcacao", Nome = "Demarcação e aviventação de rumos", Escala = Lote, Grupo = G2,
            Descricao = "Recolocação técnica dos marcos (piquetes) nos vértices do lote para definir os limites com os vizinhos.",
            BaseLegal = "Código Civil, arts. 1.297 e 1.298; CPC, arts. 569 a 598 (inclusive demarcação por escritura pública, art. 571).",
            Features = ProcFeature.Marcos | ProcFeature.Anuencia,
            Documentos = new[] { Matricula, Docs, Planta, Memorial, Art, new ChecklistItem("relatorio_marcos", "Relatório/quadro dos marcos implantados ou aviventados (com fotos)"), Anuencia },
            Saidas = new[] { "Quadro de marcos (tipo, código, situação) no memorial e no Excel", "Memorial com os marcos dos vértices" },
        },
        new()
        {
            Key = "georref_urbano", Nome = "Georreferenciamento urbano", Escala = Lote, Grupo = G2,
            Descricao = "Inserção das coordenadas do perímetro do lote na matrícula (exigência de muitos cartórios e prefeituras em retificações e desdobros).",
            BaseLegal = "Lei 6.015/73, arts. 176 e 225; normas da corregedoria estadual e do cartório (exigência local).",
            Features = ProcFeature.Marcos | ProcFeature.Georref | ProcFeature.Anuencia,
            Documentos = new[] { Req(), Matricula, Planta, Memorial, Art, new ChecklistItem("relatorio_gnss", "Relatório do levantamento (equipamento, base, método e precisões)") },
            Saidas = new[] { "Memorial com coordenadas SIRGAS 2000 e bloco do georreferenciamento", "Avisos de precisão dos vértices" },
        },
        new()
        {
            Key = "averbacao", Nome = "Averbação de construção ou demolição", Escala = Lote, Grupo = G3,
            Descricao = "Inclusão ou baixa de edificação na matrícula (planta aprovada, habite-se e CND da obra).",
            BaseLegal = "Lei 6.015/73, art. 167, II, 4 (averbação de edificação e demolição); Lei 8.212/91, art. 47, II (CND da obra).",
            Features = ProcFeature.Averbacao,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("alvara", "Alvará de construção (ou de demolição)", "Prefeitura"),
                new ChecklistItem("habite_se", "Habite-se / certidão de conclusão (ou de demolição)", "Prefeitura"),
                new ChecklistItem("cnd_obra", "CND da obra (Receita Federal / CNO)", "Receita Federal"),
                new ChecklistItem("planta_aprovada", "Planta aprovada pela prefeitura", "Prefeitura"), Art,
            },
            Saidas = new[] { "Quadro de averbação (área, pavimentos, alvará, habite-se, CND)", "Texto para baixa da demolição" },
        },
        new()
        {
            Key = "condominio_edilicio", Nome = "Instituição de condomínio edilício", Escala = Lote, Grupo = G3,
            Descricao = "Transformação de um lote em unidades autônomas (casas geminadas, prédio) com matrícula própria e fração ideal do terreno.",
            BaseLegal = "Código Civil, arts. 1.331 a 1.358; Lei 4.591/64; ABNT NBR 12721 (quadros de áreas e frações); Lei 6.015/73, art. 167, I, 17.",
            Features = ProcFeature.Condominio | ProcFeature.Averbacao,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("instituicao", "Instrumento de instituição e especificação do condomínio"),
                new ChecklistItem("convencao", "Convenção de condomínio (assinada por 2/3 das frações)"),
                new ChecklistItem("quadros_nbr", "Quadros de áreas da NBR 12721 assinados pelo responsável técnico"),
                new ChecklistItem("habite_se", "Habite-se e averbação da construção", "Prefeitura"), new ChecklistItem("cnd_obra", "CND da obra", "Receita Federal"), Art,
            },
            Saidas = new[] { "Memorial de instituição com quadro de unidades, áreas e frações ideais", "Planilha das frações", "Conferência: frações somam 100%" },
        },
        new()
        {
            Key = "servidao", Nome = "Instituição de servidão", Escala = Lote, Grupo = G3,
            Descricao = "Registro de direito de passagem ou de tubulação (água, esgoto, energia) numa faixa de um lote vizinho.",
            BaseLegal = "Código Civil, arts. 1.378 a 1.389; Lei 6.015/73, art. 167, I, 6.",
            Features = ProcFeature.Servidao | ProcFeature.Anuencia,
            Documentos = new[]
            {
                new ChecklistItem("escritura", "Escritura pública de instituição da servidão (ou título judicial/administrativo)", "Tabelionato de Notas"),
                Matricula, new ChecklistItem("matricula_dominante", "Matrícula do prédio dominante"), Planta,
                new ChecklistItem("memorial_faixa", "Memorial descritivo da faixa de servidão"), Art,
            },
            Saidas = new[] { "Memorial da faixa (largura, comprimento, área)", "Termo de anuência do proprietário serviente" },
        },
        new()
        {
            Key = "superficie", Nome = "Direito de superfície", Escala = Lote, Grupo = G3,
            Descricao = "Concessão a terceiro do direito de construir ou plantar no lote, por prazo determinado ou indeterminado, mantendo a propriedade do terreno.",
            BaseLegal = "Código Civil, arts. 1.369 a 1.377; Estatuto da Cidade (Lei 10.257/2001), arts. 21 a 24; Lei 6.015/73, art. 167, I, 39.",
            Features = ProcFeature.Superficie,
            Documentos = new[] { new ChecklistItem("escritura", "Escritura pública de concessão do direito de superfície", "Tabelionato de Notas"), Matricula, Docs, Planta, Memorial },
            Saidas = new[] { "Minuta descritiva da concessão (dados para a escritura)", "Memorial da área concedida" },
        },
        // ------------------------------------------------------------------ gleba
        new()
        {
            Key = "loteamento", Nome = "Loteamento", Escala = Gleba, Grupo = G4,
            Descricao = "Subdivisão da gleba em lotes com abertura de novas vias ou praças (ou prolongamento das existentes) e infraestrutura.",
            BaseLegal = "Lei 6.766/79, arts. 2º, § 1º, 4º, 6º a 9º e 18; lei municipal de parcelamento.",
            Operacao = OperationType.Parcelamento, NomeOperacao = "Loteamento",
            Features = ProcFeature.Aprovacao | ProcFeature.ViasNovas | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("diretrizes", "Diretrizes urbanísticas da prefeitura", "Prefeitura"),
                new ChecklistItem("projeto_aprovado", "Projeto urbanístico aprovado (decreto/alvará) e cronograma de obras", "Prefeitura"),
                new ChecklistItem("licenca_ambiental", "Licença ambiental", "Órgão ambiental"),
                new ChecklistItem("certidoes_18", "Certidões do art. 18 da Lei 6.766/79 (vinte anos de títulos, ações, protestos, tributos)"),
                new ChecklistItem("garantia", "Instrumento de garantia das obras (caução)", "Prefeitura"),
                new ChecklistItem("contrato_padrao", "Exemplar do contrato-padrão de venda dos lotes"), Memorial, Art,
            },
            Saidas = new[] { "Memorial do loteamento com quadro de áreas e % de áreas públicas", "Conferência das vias novas e dos percentuais do perfil urbanístico" },
        },
        new()
        {
            Key = "desmembramento", Nome = "Desmembramento", Escala = Gleba, Grupo = G4,
            Descricao = "Subdivisão da gleba em lotes aproveitando o sistema viário existente, sem abrir novas vias.",
            BaseLegal = "Lei 6.766/79, arts. 2º, § 2º, 10 e 11; lei municipal de parcelamento.",
            Operacao = OperationType.Desmembramento, NomeOperacao = "Desmembramento",
            Features = ProcFeature.Operacao | ProcFeature.Aprovacao | ProcFeature.ViaExistente | ProcFeature.Anuencia,
            Documentos = new[] { Req("Prefeitura e Cartório"), Matricula, Docs, AprovPref, Planta, Memorial, Art, Iptu, new ChecklistItem("certidoes_18", "Certidões do art. 18 da Lei 6.766/79 (quando exigidas)") },
            Saidas = new[] { "Memorial do desmembramento", "Conferência: todos os lotes com frente para via existente" },
        },
        new()
        {
            Key = "acesso_controlado", Nome = "Loteamento de acesso controlado", Escala = Gleba, Grupo = G4,
            Descricao = "Loteamento com perímetro fechado e acesso controlado pela associação, mantendo as vias públicas com permissão de uso.",
            BaseLegal = "Lei 6.766/79, art. 2º, § 8º (incluído pela Lei 13.465/2017); ato municipal de controle de acesso.",
            Operacao = OperationType.Parcelamento, NomeOperacao = "Loteamento",
            Features = ProcFeature.Aprovacao | ProcFeature.ViasNovas | ProcFeature.AcessoControlado | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("projeto_aprovado", "Projeto do loteamento aprovado", "Prefeitura"),
                new ChecklistItem("ato_controle", "Ato do município que regula o controle de acesso", "Prefeitura"),
                new ChecklistItem("associacao", "Estatuto e CNPJ da associação de moradores"), new ChecklistItem("certidoes_18", "Certidões do art. 18 da Lei 6.766/79"), Memorial, Art,
            },
            Saidas = new[] { "Memorial com as vias de uso controlado e o ato municipal", "Conferência do perímetro fechado" },
        },
        new()
        {
            Key = "condominio_lotes", Nome = "Condomínio de lotes", Escala = Gleba, Grupo = G4,
            Descricao = "Divisão da gleba em lotes privativos e áreas comuns (vias privadas, lazer), em regime de condomínio, sem doação de ruas.",
            BaseLegal = "Código Civil, art. 1.358-A (Lei 13.465/2017); Lei 6.766/79, art. 2º, § 7º; Lei 4.591/64.",
            Operacao = OperationType.Parcelamento, NomeOperacao = "Condomínio de lotes",
            Features = ProcFeature.Condominio | ProcFeature.Aprovacao | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("projeto_aprovado", "Projeto aprovado pela prefeitura", "Prefeitura"),
                new ChecklistItem("instituicao", "Instrumento de instituição do condomínio de lotes"), new ChecklistItem("convencao", "Convenção de condomínio"),
                new ChecklistItem("licenca_ambiental", "Licença ambiental", "Órgão ambiental"), Memorial, Art,
            },
            Saidas = new[] { "Memorial de instituição com quadro de lotes privativos, áreas comuns e frações", "Conferência: unidades dentro do terreno e soma das áreas" },
        },
        new()
        {
            Key = "remembramento_glebas", Nome = "Remembramento de glebas", Escala = Gleba, Grupo = G5,
            Descricao = "Junção de duas ou mais glebas contíguas do mesmo proprietário em uma matrícula, em geral antes de um loteamento.",
            BaseLegal = "Lei 6.015/73, arts. 234 e 235; imóvel rural: georreferenciamento certificado (Lei 10.267/2001).",
            Operacao = OperationType.Remembramento, NomeOperacao = "Remembramento de glebas",
            Features = ProcFeature.Operacao | ProcFeature.Contiguidade | ProcFeature.Marcos,
            Documentos = new[] { Req(), new ChecklistItem("matriculas", "Matrículas de todas as glebas", "Cartório de Registro de Imóveis"), Docs, Planta, Memorial, Art, Ccir, Itr },
            Saidas = new[] { "Memorial da gleba unificada", "Verificação de contiguidade e de mesmo proprietário" },
        },
        new()
        {
            Key = "reloteamento", Nome = "Reloteamento", Escala = Gleba, Grupo = G5,
            Descricao = "Reorganização de área já parcelada, redesenhando quadras, lotes e ruas.",
            BaseLegal = "Lei 6.766/79, arts. 23 e 28 (cancelamento e alteração de loteamento registrado, com anuência dos adquirentes atingidos).",
            Operacao = OperationType.Parcelamento, NomeOperacao = "Reloteamento",
            Features = ProcFeature.Aprovacao | ProcFeature.Fases | ProcFeature.ViasNovas | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, new ChecklistItem("anuencia_adquirentes", "Anuência dos titulares dos lotes atingidos (art. 28)"),
                new ChecklistItem("projeto_aprovado", "Novo projeto aprovado pela prefeitura", "Prefeitura"), Memorial, Art,
            },
            Saidas = new[] { "Quadro comparativo situação anterior × nova (lotes cancelados e novos)", "Memorial do novo parcelamento" },
        },
        new()
        {
            Key = "descaracterizacao", Nome = "Descaracterização de imóvel rural para urbano", Escala = Gleba, Grupo = G6,
            Descricao = "Transformação da gleba rural (ITR) em urbana (IPTU) junto ao INCRA, à prefeitura e ao cartório, antes de lotear ou desmembrar.",
            BaseLegal = "Lei 6.766/79, arts. 3º e 53 (prévia audiência do INCRA); lei municipal do perímetro urbano; normas do INCRA para atualização do SNCR.",
            Features = ProcFeature.Descaracterizacao | ProcFeature.Georref,
            Documentos = new[]
            {
                Req("INCRA"), Matricula, new ChecklistItem("lei_perimetro", "Lei municipal que incluiu a área no perímetro urbano", "Prefeitura"),
                new ChecklistItem("certidao_urbana", "Certidão da prefeitura de que o imóvel está em zona urbana/expansão", "Prefeitura"), Ccir, Itr, Car,
                new ChecklistItem("atualizacao_incra", "Atualização cadastral no SNCR (descaracterização)", "INCRA"),
                new ChecklistItem("cadastro_iptu", "Inscrição no cadastro imobiliário municipal (IPTU)", "Prefeitura"),
                new ChecklistItem("averbacao", "Averbação da descaracterização na matrícula", "Cartório de Registro de Imóveis"),
            },
            Saidas = new[] { "Histórico da descaracterização (datas e documentos)", "Avisos antes de lotear sem a descaracterização concluída" },
        },
        new()
        {
            Key = "reurb", Nome = "REURB", Escala = Gleba, Grupo = G6,
            Descricao = "Regularização fundiária urbana de núcleo informal: titulação dos ocupantes, infraestrutura e projeto urbanístico.",
            BaseLegal = "Lei 13.465/2017 e Decreto 9.310/2018.",
            Features = ProcFeature.Reurb | ProcFeature.Aprovacao,
            Documentos = new[]
            {
                new ChecklistItem("instauracao", "Instauração da REURB e classificação da modalidade (S/E)", "Prefeitura"),
                new ChecklistItem("levantamento", "Levantamento planialtimétrico georreferenciado do núcleo"),
                new ChecklistItem("projeto_urbanistico", "Projeto urbanístico (unidades, vias, áreas públicas)"),
                new ChecklistItem("memoriais_unidades", "Memoriais descritivos do núcleo e das unidades"),
                new ChecklistItem("lista_ocupantes", "Lista dos ocupantes com qualificação"), new ChecklistItem("estudo_ambiental", "Estudo técnico ambiental (quando houver APP)"),
                new ChecklistItem("termo_compromisso", "Termo de compromisso das obras de infraestrutura", "Prefeitura"),
                new ChecklistItem("crf", "Certidão de Regularização Fundiária (CRF)", "Prefeitura"),
            },
            Saidas = new[] { "Memorial do núcleo e de cada unidade (geração em massa)", "Lista de ocupantes e dados para a CRF (Excel)", "Conferência de ocupantes por unidade" },
        },
        new()
        {
            Key = "georref_rural", Nome = "Georreferenciamento (INCRA/SIGEF)", Escala = Gleba, Grupo = G7,
            Descricao = "Levantamento de alta precisão com certificação no SIGEF (obrigatório para imóveis rurais e exigido antes de parcelamentos).",
            BaseLegal = "Lei 10.267/2001; Lei 6.015/73, art. 176, §§ 3º a 5º; Decreto 4.449/2002; Norma Técnica (3ª ed.) e Manual Técnico de Limites e Confrontações (2ª ed.) do INCRA.",
            Features = ProcFeature.Marcos | ProcFeature.Georref | ProcFeature.Sigef | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, Docs, Ccir, Itr, Car, Art, Sigef,
                new ChecklistItem("anuencia", "Declarações de respeito de limites dos confrontantes"),
                new ChecklistItem("averbacao_georref", "Averbação do georreferenciamento na matrícula", "Cartório de Registro de Imóveis"),
            },
            Saidas = new[] { "Planilha ODS do SIGEF (Identificação + Perímetro)", "Memorial de georreferenciamento com quadro de marcos", "Validação de códigos, métodos e precisões do INCRA" },
        },
        new()
        {
            Key = "retificacao_gleba", Nome = "Retificação de área e demarcação da gleba", Escala = Gleba, Grupo = G7,
            Descricao = "Correção do perímetro, dos confrontantes e da área da gleba na matrícula antes de qualquer projeto de divisão.",
            BaseLegal = "Lei 6.015/73, arts. 212 e 213, II; imóvel rural: certificação SIGEF; Provimento CNJ 195/2025.",
            Features = ProcFeature.Titulo | ProcFeature.Marcos | ProcFeature.Georref | ProcFeature.Sigef | ProcFeature.Anuencia,
            Documentos = new[]
            {
                Req(), Matricula, Docs, Planta, Memorial, Art,
                new ChecklistItem("anuencia_afetadas", "Anuência dos confrontantes das divisas alteradas"), Ccir, Itr, Car,
                new ChecklistItem("sigef_quando_rural", "Certificação SIGEF (imóvel rural)", "INCRA/SIGEF"),
            },
            Saidas = new[] { "Memorial de retificação com comparativo", "Quadro de marcos", "Planilha ODS do SIGEF (gleba rural)" },
        },
    };

    public static ProcedureDef? Find(string? key) =>
        string.IsNullOrWhiteSpace(key) ? null : All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>Procedimento pelo nome (situação das versões anteriores ou nome do catálogo).</summary>
    public static ProcedureDef? FromSituacao(string? situacao, string? tipoImovel = null)
    {
        if (string.IsNullOrWhiteSpace(situacao)) return null;
        var direct = All.FirstOrDefault(p => ProcedureNames.Same(p.Nome, situacao));
        if (direct is not null) return direct;
        bool rural = string.Equals(tipoImovel, "Rural", StringComparison.OrdinalIgnoreCase);
        string s = situacao.Trim();
        if (ProcedureNames.Same(s, "Desmembramento")) return Find("desmembramento");
        if (ProcedureNames.Same(s, "Remembramento") || ProcedureNames.Same(s, "Unificação")) return Find(rural ? "remembramento_glebas" : "remembramento");
        if (ProcedureNames.Same(s, "Retificação de área")) return Find(rural ? "retificacao_gleba" : "retificacao");
        if (ProcedureNames.Same(s, "Loteamento")) return Find("loteamento");
        if (ProcedureNames.Same(s, "Condomínio")) return Find("condominio_edilicio");
        return null;
    }

    /// <summary>Validade usual de documentos (dias) – só uma sugestão para preencher; confirme com o órgão que vai receber.</summary>
    public static IReadOnlyList<(string Tipo, int? Dias, string Nota)> DocumentTypes { get; } = new List<(string, int?, string)>
    {
        ("Certidão de matrícula", 30, "Prazo usual dos cartórios e tabelionatos (30 dias)."),
        ("CCIR", null, "Vale para o exercício (ano) em que foi emitido e quitado."),
        ("CAR", null, "O recibo não vence; mantenha o cadastro atualizado."),
        ("CND federal (Receita/PGFN)", 180, "Prazo da certidão conjunta (180 dias)."),
        ("CND do ITR", 180, "Certidão do imóvel rural na Receita Federal."),
        ("CND municipal (IPTU)", null, "Prazo varia por município (confira na certidão)."),
        ("CND da obra / CNO", 180, "Prazo indicado na certidão."),
        ("Certidão de ônus reais", 30, "Prazo usual (30 dias)."),
        ("Alvará", null, "Prazo indicado no alvará."),
        ("ART/RRT", null, "Não vence; precisa estar quitada."),
        ("Licença ambiental", null, "Prazo indicado na licença."),
        ("Outro", null, ""),
    };
}
