// Small helpers for native <dialog> and the header clock.
window.kd = {
  show: (id) => { const d = document.getElementById(id); if (d && !d.open) d.showModal(); },
  close: (id) => { const d = document.getElementById(id); if (d && d.open) d.close(); },
  download: (name, text) => {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(new Blob([text], { type: 'application/json' }));
    a.download = name;
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 1000);
  },
};
(function tick() {
  const el = document.getElementById('clk');
  if (el) {
    const n = new Date(new Date().toLocaleString('en-US', { timeZone: 'Asia/Bangkok' }));
    const p = (x) => String(x).padStart(2, '0');
    el.innerHTML = `${p(n.getHours())}:${p(n.getMinutes())}<span>:${p(n.getSeconds())}</span>`;
  }
  setTimeout(tick, 1000);
})();
