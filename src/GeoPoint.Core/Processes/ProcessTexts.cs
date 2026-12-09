using GeoPoint.Core.Memorial;
using GeoPoint.Core.Settings;

namespace GeoPoint.Core.Processes;

/// <summary>
/// Textos-modelo dos documentos de cada procedimento. O usuário pode alterar qualquer um nas Configurações (fica em
/// <see cref="GeoPointSettings.ProcessTexts"/>); os marcadores {PROPRIETARIO}, {MATRICULA}… são trocados pelos dados do projeto e
/// trechos entre colchetes [ … {X} … ] somem quando o dado está vazio.
/// </summary>
public static class ProcessTexts
{
    public sealed record Entry(string Key, string Titulo, string Texto);

    public static IReadOnlyList<Entry> Defaults { get; } = new List<Entry>
    {
        new("retificacao.abertura", "Retificação – abertura do memorial",
            "O presente memorial descreve o imóvel[ objeto da matrícula nº {MATRICULA}][ do {CARTORIO}], de propriedade de {PROPRIETARIO}, conforme levantamento topográfico realizado no local, para fins de retificação da sua descrição, nos termos do art. 213, II, da Lei nº 6.015/1973."),
        new("retificacao.comparativo", "Retificação – texto do quadro comparativo",
            "O quadro abaixo compara as medidas constantes do título com as apuradas no levantamento. As diferenças decorrem da descrição imprecisa do título e não alteram a posição dos limites físicos existentes."),
        new("retificacao.anuencia", "Retificação – anuência no memorial",
            "Os confrontantes abaixo identificados, proprietários dos imóveis lindeiros às divisas alteradas, declaram que conferiram a descrição acima e que concordam com os limites e as medidas nela indicados, nada tendo a opor à retificação."),
        new("demarcacao.texto", "Demarcação – texto dos marcos",
            "Os vértices do perímetro foram demarcados no terreno conforme o quadro de marcos abaixo, que indica, para cada vértice, o tipo, o código e a situação do marco (existente, implantado ou aviventado)."),
        new("georref.bloco", "Georreferenciamento – dados do levantamento",
            "As coordenadas dos vértices estão referenciadas ao Sistema Geodésico Brasileiro, SIRGAS 2000[, obtidas com {EQUIPAMENTO}][, a partir de {BASE}][, pelo método {METODO}][, em levantamento realizado em {DATA_LEVANTAMENTO}]. A precisão posicional de cada vértice consta do quadro de marcos."),
        new("averbacao.construcao", "Averbação – construção",
            "Requer-se a averbação, à margem da matrícula[ nº {MATRICULA}], da edificação abaixo descrita, construída sobre o imóvel, conforme projeto aprovado e documentos relacionados."),
        new("averbacao.demolicao", "Averbação – demolição",
            "Requer-se a averbação da demolição da edificação abaixo descrita, existente sobre o imóvel[ objeto da matrícula nº {MATRICULA}], conforme certidão de demolição expedida pelo Município, que passa a constar como terreno sem benfeitorias naquela parte."),
        new("condominio.abertura", "Condomínio – abertura",
            "O presente memorial descreve a instituição e a especificação do {DENOMINACAO}, em regime de condomínio {TIPO}, sobre o terreno[ objeto da matrícula nº {MATRICULA}], com as unidades autônomas, as áreas comuns e as frações ideais indicadas nos quadros abaixo."),
        new("servidao.abertura", "Servidão – abertura",
            "O presente memorial descreve a faixa de servidão de {FINALIDADE}, instituída sobre o imóvel serviente {SERVIENTE} em favor de {DOMINANTE}, com largura de {LARGURA}, extensão de {COMPRIMENTO} e área de {AREA}[, com prazo {PRAZO}]."),
        new("servidao.anuencia", "Servidão – declaração do serviente",
            "{PROPRIETARIO}, proprietário(s) do imóvel serviente {SERVIENTE}[, matrícula nº {MATRICULA}], declara(m) que concorda(m) com a instituição da servidão de {FINALIDADE} sobre a faixa descrita neste termo, em favor de {DOMINANTE}, nos termos dos arts. 1.378 e seguintes do Código Civil."),
        new("superficie.abertura", "Direito de superfície – abertura",
            "{PROPRIETARIO}, proprietário(s) do terreno {IMOVEL}[, matrícula nº {MATRICULA}], concede(m) a {SUPERFICIARIO} o direito de superfície sobre a área abaixo descrita, para {FINALIDADE}, por prazo {PRAZO}, nos termos dos arts. 1.369 a 1.377 do Código Civil e 21 a 24 da Lei nº 10.257/2001. Esta minuta reúne os dados técnicos para a escritura pública, que é o instrumento exigido para a concessão."),
        new("loteamento.aprovacao", "Loteamento – aprovação",
            "O parcelamento foi aprovado pelo[ {ORGAO}, por meio de] {ATO}[ nº {NUMERO}][, de {DATA}][, processo {PROCESSO}][, com prazo de {PRAZO_OBRAS} para a execução das obras]."),
        new("acesso_controlado.texto", "Acesso controlado – texto",
            "As vias do loteamento são bens públicos de uso comum e têm o acesso controlado nos termos do art. 2º, § 8º, da Lei nº 6.766/1979[, conforme {ATO_PERMISSAO}][, a cargo de {ASSOCIACAO}], sendo vedado impedir o acesso de pedestres ou de condutores de veículos não residentes devidamente identificados ou cadastrados."),
        new("reurb.abertura", "REURB – abertura",
            "O presente memorial descreve o núcleo urbano informal {NUCLEO}, objeto de regularização fundiária urbana na modalidade {MODALIDADE} (Lei nº 13.465/2017 e Decreto nº 9.310/2018)[, processo {PROCESSO}], com as unidades, o sistema viário e as áreas públicas indicadas abaixo."),
        new("descaracterizacao.texto", "Descaracterização – texto",
            "O imóvel[, cadastrado no SNCR sob o código {SNCR},] foi incluído no perímetro urbano[ pela {LEI}][ de {DATA_LEI}], ficando sujeito ao IPTU e às normas urbanísticas do Município, nos termos dos arts. 3º e 53 da Lei nº 6.766/1979."),
        new("reloteamento.texto", "Reloteamento – texto",
            "O presente reloteamento altera o parcelamento anteriormente registrado, cancelando os lotes relacionados como \"anteriores\" e criando os lotes \"novos\" do quadro comparativo, nos termos dos arts. 23 e 28 da Lei nº 6.766/1979, com a anuência dos titulares dos lotes atingidos."),
    };

    public static Entry? Find(string key) => Defaults.FirstOrDefault(e => e.Key == key);

    /// <summary>Texto do usuário (se alterado) ou o padrão.</summary>
    public static string Get(GeoPointSettings? s, string key)
    {
        if (s?.ProcessTexts is { } d && d.TryGetValue(key, out var t) && !string.IsNullOrWhiteSpace(t)) return t;
        return Find(key)?.Texto ?? "";
    }

    /// <summary>Texto com os marcadores trocados pelos valores (trechos opcionais vazios somem; espaços duplicados saem).</summary>
    public static string Fill(GeoPointSettings? s, string key, IReadOnlyDictionary<string, string> values)
    {
        var dict = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
        string r = MemorialPhrases.Apply(Get(s, key), dict);
        while (r.Contains("  ")) r = r.Replace("  ", " ");
        return r.Replace(" ,", ",").Replace(" .", ".").Trim();
    }
}
