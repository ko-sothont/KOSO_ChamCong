// Small helpers for native <dialog> and the header clock.
window.kd = {
  onceToday: (key) => { try { if (localStorage.getItem(key)) return false; localStorage.setItem(key, "1"); } catch { } return true; },
  show: (id) => { const d = document.getElementById(id); if (d && !d.open) d.showModal(); },
  close: (id) => { const d = document.getElementById(id); if (d && d.open) d.close(); },
  // Scrolls to an element that may appear only after the next page renders (tries for ~4s).
  scrollTo: (id) => {
    if (!id) return;
    let n = 0;
    const t = setInterval(() => {
      const el = document.getElementById(id);
      if (el) { el.scrollIntoView({ behavior: 'smooth', block: 'start' }); clearInterval(t); }
      else if (++n > 40) clearInterval(t);
    }, 100);
  },
  downloadB64: (name, b64, mime) => {
    const bin = atob(b64), buf = new Uint8Array(bin.length);
    for (let i = 0; i < bin.length; i++) buf[i] = bin.charCodeAt(i);
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([buf], { type: mime }));
    a.download = name;
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  },
  download: (name, text) => {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
    a.download = name;
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  },
  focus: (sel) => document.querySelector(sel)?.focus(),
  // Dark is the default; the choice is remembered per browser.
  toggleTheme: () => {
    const next = document.documentElement.dataset.theme === 'light' ? 'dark' : 'light';
    document.documentElement.dataset.theme = next;
    try { localStorage.setItem('kd-theme', next); } catch { }
  },
};
// Enter in an input with data-enter="<button id>" clicks that button instead of submitting the form.
document.addEventListener('keydown', (e) => {
  if (e.key === 'Enter' && e.target.matches?.('input[data-enter]')) { e.preventDefault(); document.getElementById(e.target.dataset.enter)?.click(); }
});
// Kanban cards: some browsers only start a drag when data is set.
document.addEventListener('dragstart', (e) => { const c = e.target.closest?.('.kc'); if (c) e.dataTransfer.setData('text/plain', c.dataset.t || ''); });
(function tick() {
  const el = document.getElementById('clk');
  if (el) {
    const n = new Date(new Date().toLocaleString('en-US', { timeZone: 'Asia/Bangkok' }));
    const p = (x) => String(x).padStart(2, '0');
    el.innerHTML = `${p(n.getHours())}:${p(n.getMinutes())}<span>:${p(n.getSeconds())}</span>`;
  }
  setTimeout(tick, 1000);
})();

// Header drop-down menus (<details>): close on outside click, on Escape and after choosing an item.
document.addEventListener('click', (e) => {
  document.querySelectorAll('details.navdd[open]').forEach((d) => {
    if (!d.contains(e.target) || e.target.closest('.ddmenu a')) d.open = false;
  });
});
document.addEventListener('keydown', (e) => {
  if (e.key !== 'Escape') return;
  document.querySelectorAll('details.navdd[open]').forEach((d) => { d.open = false; d.querySelector('summary')?.focus(); });
});
