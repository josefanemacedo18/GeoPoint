using GeoPoint.Core.Model;

namespace GeoPoint.Core.Processes;

/// <summary>Projetos antigos → 1.18 (dados dos processos) e escolha do procedimento da fase.</summary>
public static class ProcessMigration
{
    /// <summary>Versão do esquema dos dados a partir da 1.18.</summary>
    public const int CurrentSchema = 2;

    /// <summary>Listas e registros novos nunca nulos (dados antigos ou JSON com null).</summary>
    public static void Normalize(ParcelProject p)
    {
        p.Processos ??= new();
        p.Servidoes ??= new();
        p.Superficies ??= new();
        p.Condominios ??= new();
        p.Audit ??= new();
        p.Info ??= new ProjectInfo();
        p.Info.Georref ??= new GeorefInfo();
        foreach (var pr in p.Processos)
        {
            pr.Checklist ??= new();
            pr.Aprovacao ??= new();
            pr.AcessoControlado ??= new();
            pr.Descaracterizacao ??= new();
            pr.Descaracterizacao.Historico ??= new();
            pr.Reurb ??= new();
        }
        foreach (var c in p.Condominios) c.Unidades ??= new();
        foreach (var s in p.Superficies) s.Superficiarios ??= new();
        foreach (var f in p.Fases ?? new()) f.Marcos ??= new();
        foreach (var l in p.Lots ?? new())
        {
            l.Titulo ??= new TitleRecord();
            l.Cadeia ??= new();
            l.Certidoes ??= new();
            l.Ocupantes ??= new();
            l.EdgeInfos ??= new();
            foreach (var e in l.EdgeInfos)
            {
                e.TipoLimite ??= "";
                e.ConfrontanteCns ??= "";
                e.ConfrontanteMatricula ??= "";
            }
        }
    }

    /// <summary>Precisa migrar (e fazer a cópia de segurança antes)?</summary>
    public static bool NeedsMigration(ParcelProject p) => p.SchemaVersion < CurrentSchema;

    /// <summary>
    /// Migra para a 1.18: cada fase cuja situação é um procedimento conhecido recebe o processo correspondente. Não muda lotes,
    /// geometria nem documentos. Devolve true quando algo mudou.
    /// </summary>
    public static bool Migrate(ParcelProject p)
    {
        Normalize(p);
        if (!NeedsMigration(p)) return false;
        foreach (var f in p.Fases)
        {
            if (p.Processos.Any(x => x.FaseId == f.Id)) continue;
            var def = ProcedureCatalog.FromSituacao(string.IsNullOrWhiteSpace(f.Situacao) ? p.Info?.Situacao : f.Situacao, p.Info?.TipoImovel);
            if (def is null) continue;
            p.Processos.Add(new ProcessRecord { FaseId = f.Id, ProcedureKey = def.Key });
        }
        p.SchemaVersion = CurrentSchema;
        p.Log("Migração 1.18", "Dados dos processos criados a partir da situação de cada fase.");
        return true;
    }

    /// <summary>Nome que vai para a situação da fase (título dos documentos e das pranchas).</summary>
    public static string SituacaoName(ProcedureDef def) =>
        def.Has(ProcFeature.Operacao) && !string.IsNullOrWhiteSpace(def.NomeOperacao) ? def.NomeOperacao : def.Nome;

    /// <summary>Escolhe o procedimento da fase ativa (grava também a situação da fase).</summary>
    public static ProcessRecord SetProcedure(ParcelProject p, string key)
    {
        var def = ProcedureCatalog.Find(key) ?? throw new ArgumentException("Procedimento desconhecido: " + key);
        var pr = p.EnsureProcess();
        if (!string.Equals(pr.ProcedureKey, def.Key, StringComparison.OrdinalIgnoreCase))
            p.Log("Procedimento", $"Fase {p.Fase.Numero}: {def.Nome}");
        pr.ProcedureKey = def.Key;
        p.Fase.Situacao = SituacaoName(def);
        return pr;
    }

    /// <summary>Procedimento da fase ativa (o escolhido ou o deduzido da situação).</summary>
    public static ProcedureDef? Current(ParcelProject p) =>
        ProcedureCatalog.Find(p.Processo?.ProcedureKey) ?? ProcedureCatalog.FromSituacao(p.Situacao, p.Info?.TipoImovel);
}
