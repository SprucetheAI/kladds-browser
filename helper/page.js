// "" = straight out; "http://host:port", "https://..." or "socks5://..." = everything of this mode through there, names included
async function setRoute(route) {
  if (!route) { await chrome.proxy.settings.clear({ scope: 'regular' }); await chrome.privacy.network.webRTCIPHandlingPolicy.clear({}); return 'ok' }
  const u = new URL(route), scheme = u.protocol.slice(0, -1);
  if (!['http', 'https', 'socks4', 'socks5'].includes(scheme) || !u.hostname) return 'bad';
  const port = Number(u.port) || { http: 80, https: 443 }[scheme] || 1080;
  await chrome.proxy.settings.set({ scope: 'regular', value: { mode: 'fixed_servers', rules: { singleProxy: { scheme, host: u.hostname, port }, bypassList: ['<local>'] } } });
  await chrome.privacy.network.webRTCIPHandlingPolicy.set({ value: 'disable_non_proxied_udp' }); // calls would show the real address otherwise
  const now = await chrome.proxy.settings.get({});
  return now.value.mode === 'fixed_servers' && now.levelOfControl === 'controlled_by_this_extension' ? 'ok' : 'bad';
}
