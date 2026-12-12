export function askAiAbout(context: string) {
  sessionStorage.setItem('marketpilot.ai-context', context.slice(0, 500));
  window.dispatchEvent(new CustomEvent('mpa-navigate', { detail: 'ai' }));
}
