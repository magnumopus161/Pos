(() => {
  const card = document.getElementById('lan-server-connection');
  const text = (el) => (el?.textContent || '').replace(/\s+/g, ' ').trim();
  return {
    url: location.href,
    cardPresent: !!card,
    cardText: text(card).slice(0, 500),
    endpointValue: document.getElementById('lan-server-endpoint')?.value ?? null,
    pinValue: document.getElementById('lan-server-pin')?.value ?? null,
    notRunning: text(document.getElementById('lan-server-not-running')).slice(0, 300),
    rotateTrigger: !!document.getElementById('lan-rotate-identity-trigger'),
    heading: text(document.querySelector('h1')).slice(0, 80)
  };
})()
