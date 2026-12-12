(async () => {
  // Open the mobile navigation Sheet, then follow the Settings link.
  const open = [...document.querySelectorAll('button')].find(b => (b.getAttribute('aria-label') || '') === 'Mở điều hướng');
  if (open) { open.click(); await new Promise(r => setTimeout(r, 1200)); }
  const link = document.querySelector('a[href="/settings"]');
  if (!link) {
    return {
      openFound: !!open,
      clicked: false,
      links: [...document.querySelectorAll('a[href]')].map(a => a.getAttribute('href')).slice(0, 40)
    };
  }
  link.click();
  await new Promise(r => setTimeout(r, 1800));
  return { openFound: !!open, clicked: true, url: location.href };
})()
