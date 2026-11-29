using Erp.Core.Domain;

namespace Erp.Core.Services;

/// <summary>Un pointage brut pour le calcul (heure locale de l'appareil, sens éventuel).</summary>
public record PointageCalc(long Id, DateTime DateHeure, SensPointage Sens);

/// <summary>Règles de présence de l'entreprise (fiche employeur), surchargées par l'horaire si besoin.</summary>
public record ReglesPresence(int ToleranceRetardMin = 10, int ToleranceDepartMin = 10, int SeuilHeuresSupMin = 15, int AntiDoublonMin = 2,
    int DebutNuit = 21, int FinNuit = 6);

/// <summary>Contexte d'une journée : horaire prévu, férié, absence approuvée, dispense de pointage.</summary>
public record JourneeCalc(DateOnly Date, HoraireTravail? Horaire, bool Ferie, TypeAbsence? Absence, bool DemiJourneeAbsence, bool Dispense);

public record ResultatJour(StatutPresence Statut, DateTime? DebutPrevu, DateTime? FinPrevue, int MinutesPrevues, DateTime? Entree, DateTime? Sortie,
    int NbPointages, int MinutesTravaillees, int RetardMin, int DepartAnticipeMin, int HeuresSupMin, int MinutesNuit, int? TypeAbsenceId,
    List<(DateTime Debut, DateTime Fin)> Intervalles, bool Incomplet);

/// <summary>
/// Calcul de la présence d'une journée à partir de l'horaire prévu et des pointages :
/// dédoublonnage, appariement entrée / sortie (sens donné par l'appareil ou alterné), pause, retard, départ anticipé,
/// heures supplémentaires, heures de nuit, statut (présent, retard, absent, incomplet, repos, férié, congé, absence).
/// </summary>
public static class PresenceCalculs
{
    /// <summary>Début et fin prévus (la fin passe au lendemain pour un poste de nuit).</summary>
    public static (DateTime Debut, DateTime Fin) Prevu(DateOnly d, HoraireTravail h)
    {
        var debut = d.ToDateTime(h.Debut);
        var finH = h.FinJournee;
        var fin = d.ToDateTime(finH);
        if (fin <= debut) fin = fin.AddDays(1);
        return (debut, fin);
    }

    /// <summary>Fenêtre où un pointage est rattaché à la journée : de « avant début » à « après fin ».</summary>
    public static (DateTime De, DateTime A) Fenetre(DateOnly d, HoraireTravail? h)
    {
        if (h == null) return (d.ToDateTime(new TimeOnly(4, 0)), d.AddDays(1).ToDateTime(new TimeOnly(4, 0)));
        var (debut, fin) = Prevu(d, h);
        return (debut.AddMinutes(-h.AvantDebutMin), fin.AddMinutes(h.ApresFinMin));
    }

    /// <summary>Supprime les pointages répétés à moins de <paramref name="antiDoublonMin"/> minutes (badge passé deux fois).</summary>
    public static List<PointageCalc> Dedoublonner(IEnumerable<PointageCalc> p, int antiDoublonMin)
    {
        var res = new List<PointageCalc>();
        foreach (var x in p.OrderBy(x => x.DateHeure))
            if (res.Count == 0 || (x.DateHeure - res[^1].DateHeure).TotalMinutes >= antiDoublonMin) res.Add(x);
        return res;
    }

    /// <summary>Appariement : un sens explicite est respecté, « auto » alterne entrée / sortie. Renvoie les intervalles et s'il reste un pointage orphelin.</summary>
    public static (List<(DateTime Debut, DateTime Fin)> Intervalles, bool Orphelin) Apparier(IReadOnlyList<PointageCalc> p)
    {
        var res = new List<(DateTime, DateTime)>();
        DateTime? ouvert = null;
        var orphelin = false;
        foreach (var x in p)
        {
            var entree = x.Sens switch
            {
                SensPointage.Entree or SensPointage.FinPause => true,
                SensPointage.Sortie or SensPointage.DebutPause => false,
                _ => ouvert == null,
            };
            if (entree)
            {
                if (ouvert != null) orphelin = true; // deux entrées de suite : la première n'a pas de sortie
                ouvert = x.DateHeure;
            }
            else if (ouvert != null) { res.Add((ouvert.Value, x.DateHeure)); ouvert = null; }
            else orphelin = true; // sortie sans entrée
        }
        if (ouvert != null) orphelin = true;
        return (res, orphelin);
    }

    static int Min(TimeSpan t) => (int)Math.Round(t.TotalMinutes);

    /// <summary>Minutes de nuit (par défaut 21 h – 6 h) contenues dans les intervalles.</summary>
    public static int MinutesNuit(IEnumerable<(DateTime Debut, DateTime Fin)> intervalles, int debutNuit = 21, int finNuit = 6)
    {
        var total = 0;
        foreach (var (a, b) in intervalles)
            for (var j = a.Date.AddDays(-1); j <= b.Date; j = j.AddDays(1))
            {
                var n1 = j.AddHours(debutNuit);
                var n2 = j.AddDays(1).AddHours(finNuit);
                var de = a > n1 ? a : n1;
                var fin = b < n2 ? b : n2;
                if (fin > de) total += Min(fin - de);
            }
        return total;
    }

    public static ResultatJour Calculer(JourneeCalc j, IEnumerable<PointageCalc> pointages, ReglesPresence r)
    {
        var h = j.Horaire;
        DateTime? debutPrevu = null, finPrevue = null;
        var prevues = 0;
        if (h != null) { (debutPrevu, finPrevue) = Prevu(j.Date, h); prevues = h.DureeMin; }
        if (j.Absence != null && j.DemiJourneeAbsence) prevues /= 2;

        var p = Dedoublonner(pointages, r.AntiDoublonMin);
        var (intervalles, orphelin) = Apparier(p);
        var travaillees = intervalles.Sum(i => Min(i.Fin - i.Debut));
        // Une seule entrée / sortie sur un horaire avec pause : la pause non pointée est déduite
        if (h != null && h.Debut2 == null && h.PauseMin > 0 && intervalles.Count == 1 && travaillees > 5 * 60)
            travaillees = Math.Max(0, travaillees - h.PauseMin);
        DateTime? entree = p.Count > 0 ? p[0].DateHeure : null;
        DateTime? sortie = p.Count > 1 ? p[^1].DateHeure : null;

        var tolR = h?.ToleranceRetardMin ?? r.ToleranceRetardMin;
        var tolD = h?.ToleranceDepartMin ?? r.ToleranceDepartMin;
        var retard = 0; var depart = 0;
        if (h != null && entree != null && j.Absence == null)
        {
            var e = Min(entree.Value - debutPrevu!.Value);
            if (e > tolR) retard = e;
            if (sortie != null)
            {
                var s = Min(finPrevue!.Value - sortie.Value);
                if (s > tolD) depart = s;
            }
        }
        var nuit = MinutesNuit(intervalles, r.DebutNuit, r.FinNuit);
        int Sup(int trav, int prev) => trav - prev >= r.SeuilHeuresSupMin ? trav - prev : 0;

        StatutPresence statut;
        int? typeAbsence = null;
        if (j.Absence != null)
        {
            typeAbsence = j.Absence.Id;
            if (j.Absence.CommePresence)
            {
                statut = StatutPresence.Present;
                if (p.Count == 0) travaillees = h?.DureeMin ?? 0;
            }
            else statut = j.Absence.DecompteConges ? StatutPresence.Conge : StatutPresence.Absence;
            if (!j.DemiJourneeAbsence && !j.Absence.CommePresence) { retard = 0; depart = 0; }
        }
        else if (j.Ferie && p.Count == 0) { statut = StatutPresence.Ferie; prevues = 0; }
        else if (h == null || j.Ferie)
        {
            // Repos ou férié travaillé : tout le temps pointé est du supplémentaire
            prevues = 0; retard = 0; depart = 0;
            statut = p.Count == 0 ? StatutPresence.Repos : orphelin && intervalles.Count == 0 ? StatutPresence.Incomplet : StatutPresence.NonPlanifie;
        }
        else if (j.Dispense) { statut = StatutPresence.Present; if (p.Count == 0) travaillees = prevues; retard = 0; depart = 0; }
        else if (p.Count == 0) statut = StatutPresence.Absent;
        else if (orphelin) statut = StatutPresence.Incomplet;
        else if (retard > 0) statut = StatutPresence.Retard;
        else statut = StatutPresence.Present;

        var sup = statut is StatutPresence.Ferie or StatutPresence.Repos or StatutPresence.Absent ? 0 : Sup(travaillees, prevues);
        return new ResultatJour(statut, debutPrevu, finPrevue, prevues, entree, sortie, p.Count, travaillees, retard, depart, sup, nuit, typeAbsence,
            intervalles, orphelin);
    }

    /// <summary>Jour du cycle pour un planning : jour de semaine (0 = dimanche) ou rang dans la rotation depuis la date de référence.</summary>
    public static int JourCycle(PlanningType pt, DateOnly d)
    {
        if (!pt.Rotation) return (int)d.DayOfWeek;
        var cycle = Math.Max(1, pt.DureeCycle);
        var reference = pt.DateReference ?? new DateOnly(d.Year, 1, 1);
        var n = d.DayNumber - reference.DayNumber;
        return ((n % cycle) + cycle) % cycle;
    }

    /// <summary>
    /// Nombre de jours ouvrables décomptés pour un congé : jours de repos hebdomadaire et fériés chômés exclus,
    /// samedi compté ou non, demi-journées au début et à la fin.
    /// </summary>
    public static decimal JoursDecomptes(DateOnly du, DateOnly au, ISet<int> joursRepos, bool compterSamedi, ISet<DateOnly> feries,
        bool debutApresMidi = false, bool finMatin = false)
    {
        if (au < du) return 0;
        decimal n = 0;
        for (var d = du; d <= au; d = d.AddDays(1))
        {
            var dw = (int)d.DayOfWeek;
            if (joursRepos.Contains(dw) || feries.Contains(d)) continue;
            if (dw == 6 && !compterSamedi) continue;
            var v = 1m;
            if (d == du && debutApresMidi) v -= 0.5m;
            if (d == au && finMatin) v -= 0.5m;
            n += Math.Max(0, v);
        }
        return n;
    }

    /// <summary>Jours de repos hebdomadaire depuis le paramètre (« 0 » = dimanche, « 0,6 » = dimanche et samedi).</summary>
    public static HashSet<int> JoursRepos(string? s) =>
        (s ?? "0").Split(',', ';', ' ').Select(x => int.TryParse(x.Trim(), out var v) ? v : -1).Where(v => v is >= 0 and <= 6).ToHashSet();

    /// <summary>Lecture souple d'une ligne de pointage exportée (ZKTeco attlog, CSV) : code, date et heure, sens éventuel.</summary>
    public static (string Code, DateTime DateHeure, SensPointage Sens)? LireLigne(string ligne)
    {
        var champs = ligne.Split('\t', ';', ',', '|').Select(x => x.Trim().Trim('"')).Where(x => x.Length > 0).ToList();
        if (champs.Count < 2) return null;
        var code = champs[0];
        if (!code.Any(char.IsLetterOrDigit) || code.Contains(':')) return null;
        string[] formats = ["yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm", "dd/MM/yyyy HH:mm:ss", "dd/MM/yyyy HH:mm", "yyyy/MM/dd HH:mm:ss", "dd-MM-yyyy HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss", "dd.MM.yyyy HH:mm:ss", "yyyy-MM-dd", "dd/MM/yyyy"];
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        DateTime? dh = null; var i = 1;
        if (DateTime.TryParseExact(champs[1], formats, ci, System.Globalization.DateTimeStyles.None, out var a))
        {
            dh = a;
            if (a.TimeOfDay == TimeSpan.Zero && champs.Count > 2 && TimeOnly.TryParse(champs[2], ci, out var t)) { dh = a.Date + t.ToTimeSpan(); i = 2; }
        }
        if (dh == null) return null;
        var sens = SensPointage.Auto;
        if (champs.Count > i + 1)
        {
            var s = champs[i + 1].ToLowerInvariant();
            sens = s switch
            {
                "0" or "in" or "e" or "entree" or "entrée" or "i" or "checkin" or "check-in" or "4" => SensPointage.Entree,
                "1" or "out" or "s" or "sortie" or "o" or "checkout" or "check-out" or "5" => SensPointage.Sortie,
                "2" => SensPointage.DebutPause,
                "3" => SensPointage.FinPause,
                _ => SensPointage.Auto,
            };
        }
        return (code, DateTime.SpecifyKind(dh.Value, DateTimeKind.Unspecified), sens);
    }
}
