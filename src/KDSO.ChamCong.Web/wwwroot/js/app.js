// Small helpers for native <dialog> and the header clock.
window.kd = {
  show: (id) => { const d = document.getElementById(id); if (d && !d.open) d.showModal(); },
  close: (id) => { const d = document.getElementById(id); if (d && d.open) d.close(); },
  focus: (sel) => document.querySelector(sel)?.focus(),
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
