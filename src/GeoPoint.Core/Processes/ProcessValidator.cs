using GeoPoint.Core.Calc;
using GeoPoint.Core.Model;
using GeoPoint.Core.Topology;
using GeoPoint.Core.Urban;

namespace GeoPoint.Core.Processes;

/// <summary>Verificações do procedimento da fase ativa (entram na Verificação do projeto e no pacote do processo).</summary>
public static class ProcessValidator
{
    /// <summary>Marco temporal da REURB: núcleos informais existentes até esta data (Lei 13.465/2017, art. 9º, § 2º).</summary>
    public static readonly DateTime ReurbMarcoTemporal = new(2016, 12, 22);

    /// <summary>Procedimentos que parcelam solo urbano (exigem área urbana ou de expansão urbana).</summary>
    private static readonly string[] UrbanParcel = { "loteamento", "desmembramento", "acesso_controlado", "condominio_lotes", "reloteamento" };

    public static List<ValidationIssue> Validate(ProjectContext ctx, DateTime? today = null)
    {
        var res = new List<ValidationIssue>();
        var p = ctx.Project;
        var now = today ?? DateTime.Today;

        // Vencimento de documentos (sempre).
        foreach (var a in Validity.Alerts(p, now, Math.Max(0, ctx.Settings.ValidityWarningDays)))
            res.Add(new ValidationIssue
            {
                Severity = a.Expired ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info, Category = "Validade de documentos",
                LotId = a.Lot.Id, LotName = a.Lot.DisplayName, Message = a.Text,
            });

        var def = ProcessMigration.Current(p);
        if (def is null) return res;
        var proc = p.Processo;
        string cat = def.Nome;
        void Add(DiagnosticSeverity s, string msg, LotRecord? lot = null) =>
            res.Add(new ValidationIssue { Severity = s, Category = cat, Message = msg, LotId = lot?.Id, LotName = lot?.DisplayName ?? "" });

        var lots = ProjectContext.SortLots(p.ActiveLots).ToList();

        // Lista de documentos.
        if (proc is not null && def.Documentos.Count > 0)
        {
            int pend = def.Documentos.Count(d => !(proc.Checklist.TryGetValue(d.Key, out var st) && st.Feito));
            if (pend > 0) Add(DiagnosticSeverity.Info, $"{pend} de {def.Documentos.Count} documento(s) da lista ainda não conferido(s) (Processo › Documentos).");
        }

        // Remembramento: contiguidade e mesmo proprietário.
        if (def.Has(ProcFeature.Contiguidade))
            foreach (var op in p.PhaseOperations.Where(o => o.Type == OperationType.Remembramento))
            {
                var parents = op.ParentIds.Select(p.FindLot).OfType<LotRecord>().ToList();
                foreach (var m in Contiguity.CheckMerge(p, parents)) Add(DiagnosticSeverity.Warning, $"{op.Label}: {m}");
            }

        // Retificação: título.
        if (def.Has(ProcFeature.Titulo))
        {
            var targets = lots.Where(l => !LotUseInfo.IsDeduction(l.Uso)).ToList();
            foreach (var l in targets)
            {
                if ((l.Titulo?.IsEmpty ?? true) && l.AreaTitulo is null)
                { Add(DiagnosticSeverity.Warning, "Medidas do título não informadas (Processo › Título): sem elas não há quadro comparativo.", l); continue; }
                RetificacaoResult rr;
                try { rr = Retificacao.Analyze(ctx, l, proc?.AnuenciaSoDivisasAfetadas ?? true); } catch { continue; }
                foreach (var w in rr.Avisos) Add(DiagnosticSeverity.Info, w, l);
                if (rr.Afetados.Count > 0)
                    Add(DiagnosticSeverity.Info, $"Anuência necessária de {rr.Afetados.Count} confrontante(s): {string.Join(", ", rr.Afetados.Select(g => g.Nome))}.", l);
            }
        }

        // Marcos e georreferenciamento.
        bool sigef = def.Has(ProcFeature.Sigef);
        if (def.Has(ProcFeature.Marcos) || def.Has(ProcFeature.Georref))
        {
            foreach (var l in lots.Where(l => !LotUseInfo.IsDeduction(l.Uso)))
            {
                List<MarcoLine> ms;
                try { ms = Marcos.Lines(ctx, l); } catch { continue; }
                int sem = ms.Count(m => m.Marco is null || string.IsNullOrWhiteSpace(m.Marco.Tipo));
                if (sem > 0 && !sigef) Add(DiagnosticSeverity.Info, $"{sem} vértice(s) sem tipo de marco (Processo › Marcos).", l);
                foreach (var m in ms) foreach (var msg in Marcos.Check(m, sigef)) Add(DiagnosticSeverity.Warning, msg, l);
                if (sigef)
                {
                    var r = ctx.Report(l);
                    int semLim = r.Segments.Count(s => string.IsNullOrWhiteSpace(s.Info?.TipoLimite));
                    if (semLim > 0) Add(DiagnosticSeverity.Warning, $"{semLim} divisa(s) sem tipo de limite do INCRA (LA/LN).", l);
                    int semReg = r.Segments.Count(s => s.ConfrontanteTipo != ConfrontanteTipo.Via && !s.Testada &&
                        string.IsNullOrWhiteSpace(s.Info?.ConfrontanteMatricula) &&
                        (p.FindLot(s.ConfrontanteLotId) is not { } nb || string.IsNullOrWhiteSpace(nb.Matricula)));
                    if (semReg > 0) Add(DiagnosticSeverity.Info, $"{semReg} divisa(s) sem matrícula do confrontante (o SIGEF pede CNS e matrícula quando o vizinho é registrado).", l);
                }
            }
            foreach (var d in Marcos.DuplicateCodes(p.Fase)) Add(DiagnosticSeverity.Error, $"Código de vértice repetido: {d}.");
            var g = p.Info.Georref ?? new GeorefInfo();
            if (def.Has(ProcFeature.Georref))
            {
                if (string.IsNullOrWhiteSpace(g.Equipamento) || string.IsNullOrWhiteSpace(g.Metodologia))
                    Add(DiagnosticSeverity.Info, "Informe equipamento e metodologia do levantamento (Processo › Georreferenciamento).");
                if (!p.Reference.IsSet) Add(DiagnosticSeverity.Warning, "Projeto sem ponto de referência: não há coordenadas SIRGAS 2000 para o georreferenciamento.");
                else if (p.Reference.Precision is not (PrecisionClass.GnssRtk or PrecisionClass.MarcoOficial))
                    Add(DiagnosticSeverity.Warning, $"Referência de {PrecisionInfo.Label(p.Reference.Precision)}: georreferenciamento para registro exige levantamento geodésico (GNSS/marco oficial).");
            }
            if (sigef)
            {
                if (!IncraRules.IsValidCredenciado(ctx.Settings.Technician.CodigoCredenciado))
                    Add(DiagnosticSeverity.Warning, "Código do credenciado no INCRA não informado (Configurações › Responsável técnico).");
                if (string.IsNullOrWhiteSpace(g.Cns) && g.Situacao == "Imóvel Registrado")
                    Add(DiagnosticSeverity.Info, "CNS do cartório não informado (Processo › Georreferenciamento).");
            }
        }

        // Averbação.
        if (def.Has(ProcFeature.Averbacao) && def.Key == "averbacao")
        {
            var bs = p.PhaseBuildings.ToList();
            if (bs.Count == 0) Add(DiagnosticSeverity.Warning, "Nenhuma edificação desenhada (Construção Existente) para averbar.");
            foreach (var b in bs)
            {
                if (b.Situacao is BuildingStatus.Averbada) continue;
                if (b.Situacao == BuildingStatus.Demolida)
                {
                    if (string.IsNullOrWhiteSpace(b.Alvara) && string.IsNullOrWhiteSpace(b.HabiteSe))
                        Add(DiagnosticSeverity.Info, $"{b.Nome}: informe o alvará ou a certidão de demolição.");
                    continue;
                }
                var falta = new List<string>();
                if (string.IsNullOrWhiteSpace(b.Alvara)) falta.Add("alvará");
                if (b.Situacao == BuildingStatus.AAverbar && string.IsNullOrWhiteSpace(b.HabiteSe)) falta.Add("habite-se");
                if (b.Situacao == BuildingStatus.AAverbar && string.IsNullOrWhiteSpace(b.Cnd)) falta.Add("CND da obra");
                if (falta.Count > 0) Add(DiagnosticSeverity.Info, $"{b.Nome}: falta(m) {string.Join(", ", falta)}.");
            }
        }

        // Condomínio.
        if (def.Has(ProcFeature.Condominio))
        {
            var cs = p.Condominios.Where(c => c.FaseId == p.Fase.Id).ToList();
            if (cs.Count == 0) Add(DiagnosticSeverity.Warning, "Nenhum condomínio cadastrado (Processo › Condomínio).");
            foreach (var c in cs)
                foreach (var m in Condominio.Compute(ctx, c).Problemas) Add(DiagnosticSeverity.Warning, $"{c.Denominacao}: {m}");
        }

        // Servidão.
        if (def.Has(ProcFeature.Servidao))
        {
            var ss = p.Servidoes.Where(s => s.FaseId == p.Fase.Id).ToList();
            if (ss.Count == 0) Add(DiagnosticSeverity.Warning, "Nenhuma servidão cadastrada (Processo › Servidão).");
            foreach (var s in ss) foreach (var m in Servidao.Compute(ctx, s).Problemas) Add(DiagnosticSeverity.Warning, m);
        }

        // Direito de superfície.
        if (def.Has(ProcFeature.Superficie))
        {
            var ss = p.Superficies.Where(s => s.FaseId == p.Fase.Id).ToList();
            if (ss.Count == 0) Add(DiagnosticSeverity.Warning, "Nenhuma concessão de direito de superfície cadastrada (Processo › Superfície).");
            foreach (var s in ss)
            {
                if (p.FindLot(s.LotId) is null) Add(DiagnosticSeverity.Warning, "Direito de superfície sem o terreno escolhido.");
                if (Owners.Clean(s.Superficiarios).Count == 0) Add(DiagnosticSeverity.Warning, "Informe o(s) superficiário(s).");
                if (s.TipoPrazo == "Determinado" && string.IsNullOrWhiteSpace(s.Prazo)) Add(DiagnosticSeverity.Info, "Informe o prazo da concessão.");
                if (s.TipoPrazo == "Indeterminado")
                    Add(DiagnosticSeverity.Info, "Prazo indeterminado: admitido pelo Estatuto da Cidade (imóvel urbano); o Código Civil prevê prazo determinado.");
            }
        }

        // Aprovação, vias novas, via existente, acesso controlado.
        if (def.Has(ProcFeature.Aprovacao) && (proc?.Aprovacao?.IsEmpty ?? true))
            Add(DiagnosticSeverity.Info, "Dados da aprovação na prefeitura não informados (Processo › Aprovação).");
        var fasesVias = p.Vias;
        if (def.Has(ProcFeature.ViasNovas))
        {
            bool viario = lots.Any(l => l.Uso == LotUse.SistemaViario);
            bool novas = fasesVias.Any(v => v.Situacao != ViaSituacao.Existente);
            if (!viario && !novas)
                Add(DiagnosticSeverity.Warning, "Loteamento sem via nova nem área de sistema viário: se o parcelamento só usa vias existentes, o procedimento é desmembramento.");
        }
        if (def.Has(ProcFeature.ViaExistente))
        {
            foreach (var v in fasesVias.Where(v => v.Situacao != ViaSituacao.Existente))
                Add(DiagnosticSeverity.Warning, $"A via {v.Nome} está como {(v.Situacao == ViaSituacao.Projetada ? "projetada" : "prolongamento")}: {def.Nome.ToLowerInvariant()} não pode abrir nem prolongar vias (seria loteamento).");
            foreach (var l in lots.Where(l => LotUseInfo.IsBuildable(l.Uso) && p.IsOperationResult(l)))
            {
                LotReport r;
                try { r = ctx.Report(l); } catch { continue; }
                var front = r.Segments.Where(s => s.Testada).ToList();
                if (front.Count == 0) { Add(DiagnosticSeverity.Warning, "Sem testada para via existente (marque a frente do lote).", l); continue; }
                var viaIds = front.Where(s => s.ConfrontanteTipo == ConfrontanteTipo.Via).Select(s => p.FindVia(s.ConfrontanteViaId)).OfType<ViaRecord>().ToList();
                if (viaIds.Any(v => v.Situacao != ViaSituacao.Existente))
                    Add(DiagnosticSeverity.Warning, "Testada em via projetada: o desmembramento só aproveita vias existentes.", l);
            }
        }
        if (def.Has(ProcFeature.AcessoControlado))
        {
            var ac = proc?.AcessoControlado ?? new AcessoControladoRecord();
            if (string.IsNullOrWhiteSpace(ac.AtoPermissao)) Add(DiagnosticSeverity.Warning, "Informe o ato municipal que regula o controle de acesso.");
            if (string.IsNullOrWhiteSpace(ac.Associacao)) Add(DiagnosticSeverity.Info, "Informe a associação responsável pelo controle de acesso.");
            if (!fasesVias.Any(v => v.AcessoControlado)) Add(DiagnosticSeverity.Warning, "Nenhuma via marcada como de acesso controlado (Vias).");
            if (fasesVias.Any(v => v.Privada)) Add(DiagnosticSeverity.Warning, "Há via marcada como privada: no acesso controlado as vias continuam públicas (via privada é do condomínio de lotes).");
            if (!lots.Any(l => l.Uso == LotUse.Gleba)) Add(DiagnosticSeverity.Info, "Desenhe a gleba (perímetro fechado do loteamento) para descrever o perímetro controlado.");
        }
        if (def.Key == "condominio_lotes" && fasesVias.Any(v => v.Situacao == ViaSituacao.Projetada && !v.Privada))
            Add(DiagnosticSeverity.Info, "No condomínio de lotes as vias internas são privadas (marque \"via privada\" ou use lotes com uso Via privada).");

        // Descaracterização antes de parcelar solo urbano; datas.
        var descs = p.Processos.Select(x => x.Descaracterizacao).Where(d => d is not null).ToList();
        if (UrbanParcel.Contains(def.Key) && string.Equals(p.Info.TipoImovel, "Rural", StringComparison.OrdinalIgnoreCase) && !descs.Any(d => d!.Concluida))
            Add(DiagnosticSeverity.Warning, "Imóvel cadastrado como rural: antes de parcelar para fins urbanos conclua a descaracterização (lei do perímetro, INCRA, IPTU, averbação) – Lei 6.766/79, arts. 3º e 53.");
        if (def.Has(ProcFeature.Descaracterizacao) && proc is not null)
        {
            var d = proc.Descaracterizacao;
            if (string.IsNullOrWhiteSpace(d.LeiPerimetro)) Add(DiagnosticSeverity.Warning, "Informe a lei municipal que incluiu a área no perímetro urbano.");
            if (string.IsNullOrWhiteSpace(d.CodigoSncr)) Add(DiagnosticSeverity.Info, "Informe o código do imóvel no SNCR/INCRA.");
            if (d.DataLeiPerimetro is DateTime dl && d.DataAtualizacaoIncra is DateTime di && di < dl)
                Add(DiagnosticSeverity.Warning, "A atualização no INCRA está datada antes da lei do perímetro urbano: confira as datas.");
            if (d.DataLeiPerimetro is DateTime dl2 && d.DataAverbacao is DateTime da && da < dl2)
                Add(DiagnosticSeverity.Warning, "A averbação está datada antes da lei do perímetro urbano: confira as datas.");
        }
        foreach (var pr in p.Processos.Where(x => x.Aprovacao?.Data is not null))
        {
            var dl = descs.Where(d => d!.DataLeiPerimetro is not null).Select(d => d!.DataLeiPerimetro!.Value).DefaultIfEmpty().Max();
            if (dl != default && pr.Aprovacao.Data!.Value < dl && UrbanParcel.Contains(ProcedureCatalog.Find(pr.ProcedureKey)?.Key ?? ""))
                Add(DiagnosticSeverity.Warning, $"Aprovação do parcelamento ({pr.Aprovacao.Data:dd/MM/yyyy}) anterior à lei do perímetro urbano ({dl:dd/MM/yyyy}).");
        }

        // REURB.
        if (def.Has(ProcFeature.Reurb))
        {
            var rb = proc?.Reurb ?? new ReurbRecord();
            if (string.IsNullOrWhiteSpace(rb.Nucleo)) Add(DiagnosticSeverity.Info, "Informe o nome do núcleo urbano informal (Processo › REURB).");
            foreach (var l in lots.Where(l => LotUseInfo.IsBuildable(l.Uso)))
            {
                var occ = (l.Ocupantes ?? new()).Where(o => !string.IsNullOrWhiteSpace(o.Nome)).ToList();
                if (occ.Count == 0) Add(rb.Modalidade == ReurbModalidade.Social ? DiagnosticSeverity.Warning : DiagnosticSeverity.Info, "Unidade sem ocupante cadastrado.", l);
                foreach (var o in occ)
                {
                    if (string.IsNullOrWhiteSpace(o.Documento)) Add(DiagnosticSeverity.Info, $"Ocupante {o.Nome} sem CPF.", l);
                    if (o.InicioPosse is DateTime ip && ip > ReurbMarcoTemporal)
                        Add(DiagnosticSeverity.Warning, $"Ocupante {o.Nome}: posse iniciada em {ip:dd/MM/yyyy}, depois de 22/12/2016 (marco do art. 9º, § 2º, da Lei 13.465/2017 para o núcleo).", l);
                }
            }
        }

        // Reloteamento.
        if (def.Has(ProcFeature.Fases))
        {
            if (p.Fases.Count < 2 || string.IsNullOrEmpty(p.Fase.BaseFaseId) && p.Fase.Numero == 0)
                Add(DiagnosticSeverity.Warning, "Reloteamento: crie uma fase nova (Fases) para desenhar o novo parcelamento sobre a situação anterior.");
            else
            {
                var cmp = Reloteamento.Compare(p);
                int canc = cmp.Count(x => x.Situacao == Reloteamento.Cancelado), novos = cmp.Count(x => x.Situacao == Reloteamento.Novo);
                Add(DiagnosticSeverity.Info, $"Reloteamento: {canc} lote(s) cancelado(s), {novos} novo(s), {cmp.Count(x => x.Situacao == Reloteamento.Alterado)} alterado(s).");
            }
        }
        return res;
    }
}
