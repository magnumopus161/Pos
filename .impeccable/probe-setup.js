(() => {
  const text = (el) => (el.textContent || '').trim();
  const scriptSources = [...document.scripts].map(s => s.src || 'inline');
  return {
    readyState: document.readyState,
    title: document.title,
    url: location.href,
    appChildren: document.getElementById('app')?.children.length ?? -1,
    headings: [...document.querySelectorAll('h1,h2')].map(text).slice(0, 8),
    inputs: [...document.querySelectorAll('input')].map(e => e.id || e.name || e.type).slice(0, 12),
    buttons: [...document.querySelectorAll('button')].map(text).slice(0, 12),
    buttonCount: document.querySelectorAll('button').length,
    formCount: document.querySelectorAll('form').length,
    dialogCount: document.querySelectorAll('dialog').length,
    blazorGlobal: typeof window.Blazor,
    unpolyGlobal: typeof window.up,
    inlineScriptCount: scriptSources.filter(s => s === 'inline').length,
    externalScripts: scriptSources.filter(s => s !== 'inline'),
    scriptCount: scriptSources.length
  };
})()
