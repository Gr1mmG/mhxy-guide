const { contextBridge, ipcRenderer } = require('electron');

contextBridge.exposeInMainWorld('mhxyDesktop', {
  openTool: id => ipcRenderer.invoke('open-desktop-tool', id),
  openGuideWatch: (collection, guide) => ipcRenderer.invoke('open-guide-watch', collection, guide),
  setGuideWatching: active => ipcRenderer.invoke('set-guide-watching', active),
  motion: process.argv.includes('--mhxy-main-window') ? {
    setReady: enabled => ipcRenderer.send('window-motion-ready', enabled),
    finishExit: () => ipcRenderer.send('window-motion-finished'),
    onExit: listener => { ipcRenderer.on('window-motion-exit', () => listener()); },
  } : null,
  guideWatchWindow: action => ipcRenderer.send('guide-watch-window', action),
  onGuideTracker: listener => {
    const receive = (_event, observation) => listener(observation);
    ipcRenderer.on('guide-tracker', receive);
    return () => ipcRenderer.removeListener('guide-tracker', receive);
  },
});
