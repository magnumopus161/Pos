(() => ({
  url: location.href,
  inputs: [...document.querySelectorAll('input')].map(e => e.id || e.name || e.type),
  buttons: [...document.querySelectorAll('button')].map(b => (b.textContent || '').trim()),
  alerts: [...document.querySelectorAll('[data-slot="alert"], [role="alert"]')].map(e => (e.textContent || '').trim()).slice(0, 4),
  bodyText: (document.body.innerText || '').replace(/\s+/g, ' ').trim().slice(0, 400)
}))()
