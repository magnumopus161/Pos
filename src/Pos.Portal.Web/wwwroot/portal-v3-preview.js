// Internal opt-in Portal CSS comparison, bundled only by the opt-in host build.
// Preview build defaults to v3 even without JS. Normal builds retain v4 links
// and do not bundle this selector script.
(() => {
  const value = new URL(location.href).searchParams.get('portal-css');
  let selection = value;
  try {
    if (value === 'v3' || value === 'v4') sessionStorage.setItem('portal-css', value);
    else selection = sessionStorage.getItem('portal-css');
  } catch { /* storage unavailable: use this request only */ }
  if (selection === 'v4') {
    const links = [
      ['portal-app-css', 'app.css'],
      ['portal-brand-css', 'brand.css'],
      ['portal-site-css', 'portal-site.css'],
    ];
    if (links.some(([id]) => !document.getElementById(id))) throw Error('Portal CSS preview links missing');
    for (const [id, href] of links) document.getElementById(id).href = href;
  } else if (!(window.CSS && CSS.supports && CSS.supports('container-type', 'inline-size'))) {
    document.write('<script src="container-fallback.v3.js"><\/script>');
  }
})();
