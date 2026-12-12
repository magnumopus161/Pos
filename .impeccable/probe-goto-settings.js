(async () => {
  const link = document.querySelector('a[href="/settings"]');
  if (!link) return { clicked: false, hrefs: [...document.querySelectorAll('a[href]')].map(a => a.getAttribute('href')).slice(0, 40) };
  link.click();
  await new Promise(r => setTimeout(r, 1500));
  return { clicked: true, url: location.href };
})()
