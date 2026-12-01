/*
 * W05 – Statisztika nézet (MeetingNotes HTML5 kliens).
 *
 * Adatforrás: GET /api/stats/meetings?from=ÉÉÉÉ-HH-NN&to=ÉÉÉÉ-HH-NN&groupBy=day|week|month
 *  - a hívás a meglévő app.js api() függvényén megy (HttpOnly süti, egységes hibakezelés, 401 -> belépés);
 *  - a szerver csak a bejelentkezett felhasználó adatait összesíti, a kliens nem küld felhasználó-azonosítót.
 * Biztonság: minden szerverről jövő szöveg textContent-tel kerül az oldalra, innerHTML-t nem használunk.
 */
(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const MAX_DAYS = 366;

  // A státuszok sorrendje, felirata és színe a diagramon és a táblázatban.
  const SERIES = [
    { key: 'completed',  label: 'Kész',         color: '#209848' },
    { key: 'inProgress', label: 'Folyamatban',  color: '#eda83a' },
    { key: 'failed',     label: 'Hibás',        color: '#d76657' },
    { key: 'cancelled',  label: 'Megszakítva',  color: '#8a9a90' },
    { key: 'other',      label: 'Ismeretlen',   color: '#c9d4cc' },
  ];

  let chart = null;
  let initialized = false;
  let requestSeq = 0; // csak a legutolsó kérés eredménye jelenhet meg (gyors szűrőváltásnál)

  // ---------- Dátumsegédek (helyi naptári nap, időzóna-csúszás nélkül) ----------
  const pad = n => String(n).padStart(2, '0');
  const isoDay = d => `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
  function parseDay(value) {
    const m = /^(\d{4})-(\d{2})-(\d{2})$/.exec(value || '');
    if (!m) return null;
    const d = new Date(Number(m[1]), Number(m[2]) - 1, Number(m[3]));
    return isoDay(d) === value ? d : null; // pl. 2026-02-30 elutasítva
  }
  const daysBetween = (a, b) => Math.round((b - a) / 86400000) + 1;
  const fmtDay = new Intl.DateTimeFormat('hu-HU', { month: 'short', day: 'numeric' });
  const fmtMonth = new Intl.DateTimeFormat('hu-HU', { year: 'numeric', month: 'short' });
  const fmtLong = new Intl.DateTimeFormat('hu-HU', { year: 'numeric', month: 'long', day: 'numeric' });
  function bucketLabel(start, groupBy) {
    const d = parseDay(start);
    if (!d) return start;
    if (groupBy === 'month') return fmtMonth.format(d);
    if (groupBy === 'week') return `${fmtDay.format(d)} hete`;
    return fmtDay.format(d);
  }

  // ---------- Szűrők ----------
  function applyPreset(preset) {
    const today = new Date(); today.setHours(0, 0, 0, 0);
    let from = new Date(today), groupBy = 'day';
    if (preset === '30d') { from.setDate(today.getDate() - 29); groupBy = 'day'; }
    else if (preset === '12w') { from.setDate(today.getDate() - 83); groupBy = 'week'; }
    else if (preset === 'year') { from = new Date(today.getFullYear(), 0, 1); groupBy = 'month'; }
    else if (preset === '12m') { from = new Date(today.getFullYear(), today.getMonth() - 11, 1); groupBy = 'month'; }
    else return;
    $('statsFrom').value = isoDay(from);
    $('statsTo').value = isoDay(today);
    $('statsGroupBy').value = groupBy;
  }

  /** Kliensoldali előszűrés: hibás időszaknál kérés sem megy ki. A szerver ugyanezt újra ellenőrzi. */
  function readFilters() {
    const from = parseDay($('statsFrom').value), to = parseDay($('statsTo').value);
    if (!from || !to) return { error: 'Add meg a kezdő és a záró napot.' };
    if (from > to) return { error: 'A kezdő nap nem lehet későbbi a záró napnál.' };
    if (daysBetween(from, to) > MAX_DAYS) return { error: `Legfeljebb ${MAX_DAYS} napos időszak kérhető le.` };
    return { from: $('statsFrom').value, to: $('statsTo').value, groupBy: $('statsGroupBy').value };
  }

  // ---------- Üzenetek ----------
  function showError(text, retry) {
    const box = $('statsError');
    box.textContent = text;
    if (retry) {
      const btn = document.createElement('button');
      btn.type = 'button'; btn.className = 'btn btn-subtle'; btn.textContent = 'Újrapróbálás';
      btn.addEventListener('click', load);
      box.append(btn);
    }
    box.hidden = false;
  }
  function clearMessages() { $('statsError').hidden = true; $('statsWarning').hidden = true; }

  // ---------- Betöltés ----------
  async function load() {
    clearMessages();
    const f = readFilters();
    if (f.error) { showError(f.error); return; }
    const seq = ++requestSeq;
    $('statsCards').setAttribute('aria-busy', 'true');
    try {
      const query = new URLSearchParams({ from: f.from, to: f.to, groupBy: f.groupBy });
      const data = await window.MeetingNotesApi.get(`/stats/meetings?${query}`);
      if (seq !== requestSeq) return; // közben újabb kérés indult
      render(data);
    } catch (err) {
      if (seq !== requestSeq) return;
      if (err?.status === 401) showError('A statisztikához be kell jelentkezned.');
      else if (err?.status === 400) showError(err.message || 'Hibás lekérdezési paraméter.');
      else if (err?.status) showError(`A statisztika nem tölthető be (HTTP ${err.status}). ${err.message || ''}`.trim(), true);
      else showError('Nem érhető el a MeetingNotesAPI. Ellenőrizd a kapcsolatot, majd próbáld újra.', true);
    } finally {
      if (seq === requestSeq) $('statsCards').setAttribute('aria-busy', 'false');
    }
  }

  // ---------- Megjelenítés ----------
  function render(data) {
    const t = data?.totals || {};
    const n = v => (Number.isFinite(v) ? v : 0);
    $('statsAll').textContent = n(t.all);
    $('statsCompleted').textContent = n(t.completed);
    $('statsInProgress').textContent = n(t.inProgress);
    $('statsFailed').textContent = n(t.failed) + n(t.cancelled);
    $('statsFailedDetail').textContent = `${n(t.failed)} hibás, ${n(t.cancelled)} megszakított`;
    $('statsRate').textContent = data?.successRatePercent == null
      ? 'Sikerességi arány: nincs lezárt feldolgozás'
      : `Sikerességi arány: ${String(data.successRatePercent).replace('.', ',')}%`;
    const from = parseDay(data?.from), to = parseDay(data?.to);
    $('statsRange').textContent = from && to ? `${fmtLong.format(from)} – ${fmtLong.format(to)}` : 'A választott időszakban';

    if (data?.statusIncomplete) {
      $('statsWarning').textContent = `${n(t.other)} megbeszélés státusza most nem kérdezhető le (az OmegaAI nem válaszolt), ezek „Ismeretlen” jelöléssel szerepelnek.`;
      $('statsWarning').hidden = false;
    }

    const buckets = Array.isArray(data?.buckets) ? data.buckets : [];
    const empty = n(t.all) === 0;
    $('statsEmpty').hidden = !empty;
    $('statsChartBox').hidden = empty;
    renderTable(buckets, data?.groupBy, t);
    if (!empty) renderChart(buckets, data?.groupBy);
    const unit = { day: 'naponta', week: 'hetente (hétfőtől)', month: 'havonta' }[data?.groupBy] || '';
    $('statsChartCaption').textContent = `Megbeszélések száma ${unit}, státusz szerint egymásra rakva.`;
  }

  function renderChart(buckets, groupBy) {
    const canvas = $('statsChart');
    if (typeof window.Chart !== 'function') {
      // Diagramkönyvtár nélkül a táblázat marad meg; erről szólunk.
      $('statsChartBox').hidden = true;
      $('statsWarning').textContent = 'A diagramkönyvtár nem töltődött be, az adatok a táblázatos nézetben láthatók.';
      $('statsWarning').hidden = false;
      document.querySelector('.stats-table-details').open = true;
      return;
    }
    const labels = buckets.map(b => bucketLabel(b.start, groupBy));
    // Az "Ismeretlen" sorozat csak akkor jelenik meg, ha van ilyen rekord.
    const datasets = SERIES
      .filter(s => s.key !== 'other' || buckets.some(b => b.other > 0))
      .map(s => ({ label: s.label, data: buckets.map(b => b[s.key] || 0), backgroundColor: s.color, borderRadius: 4, maxBarThickness: 46 }));
    if (chart) {
      // Szűrőváltáskor a meglévő diagramot frissítjük (nem hozunk létre újat).
      chart.data.labels = labels;
      chart.data.datasets = datasets;
      chart.update();
      return;
    }
    chart = new window.Chart(canvas, {
      type: 'bar',
      data: { labels, datasets },
      options: {
        responsive: true, maintainAspectRatio: false,
        animation: window.matchMedia('(prefers-reduced-motion: reduce)').matches ? false : { duration: 250 },
        scales: {
          x: { stacked: true, grid: { display: false } },
          y: { stacked: true, beginAtZero: true, ticks: { precision: 0 }, title: { display: true, text: 'Megbeszélések (db)' } },
        },
        plugins: { legend: { position: 'bottom' }, tooltip: { mode: 'index', intersect: false } },
      },
    });
  }

  /** Akadálymentes, szöveges táblázat ugyanazokkal a számokkal (képernyőolvasóhoz és ellenőrzéshez). */
  function renderTable(buckets, groupBy, totals) {
    const body = $('statsTableBody');
    body.replaceChildren();
    const row = (label, c) => {
      const tr = document.createElement('tr');
      [label, c.all, c.completed, c.failed, c.inProgress, c.cancelled, c.other].forEach(v => {
        const td = document.createElement('td');
        td.textContent = v ?? 0;
        tr.append(td);
      });
      body.append(tr);
    };
    buckets.forEach(b => row(bucketLabel(b.start, groupBy), b));
    row('Összesen', totals || {});
  }

  // ---------- Inicializálás ----------
  function init() {
    if (initialized) return;
    initialized = true;
    applyPreset('30d');
    $('statsPreset').value = '30d';
    const onFilterChange = () => { $('statsPreset').value = ''; load(); };
    $('statsFrom').addEventListener('change', onFilterChange);
    $('statsTo').addEventListener('change', onFilterChange);
    $('statsGroupBy').addEventListener('change', onFilterChange);
    $('statsPreset').addEventListener('change', e => { applyPreset(e.target.value); load(); });
    $('statsRefresh').addEventListener('click', load);
    $('statsFilters').addEventListener('submit', e => { e.preventDefault(); load(); });
  }

  /** Az app.js hívja, amikor a felhasználó a Statisztika menüpontra lép. */
  function show() {
    if (!window.MeetingNotesApi) return;
    init();
    load();
  }

  window.MeetingNotesStats = Object.freeze({ show });
})();
