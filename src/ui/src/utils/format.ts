export function formatCountdown(resetsAtUnix: number | null | undefined, nowUnix: number): string {
  if (!resetsAtUnix || resetsAtUnix <= 0) return 'Sin hora de reset';
  const diff = resetsAtUnix - nowUnix;
  if (diff <= 0) return 'Renovado · confirmar';

  const days = Math.floor(diff / 86400);
  const hours = Math.floor((diff % 86400) / 3600);
  const mins = Math.floor((diff % 3600) / 60);

  if (days > 0) return `en ${days}d ${hours}h`;
  if (hours > 0) return `en ${hours}h ${mins}m`;
  if (mins > 0) return `en ${mins}m`;
  return 'en <1m';
}

export function formatExactResetTime(resetsAtUnix: number | null | undefined): string {
  if (!resetsAtUnix || resetsAtUnix <= 0) return '';
  const date = new Date(resetsAtUnix * 1000);
  const now = new Date();
  const sameDay =
    date.getFullYear() === now.getFullYear() &&
    date.getMonth() === now.getMonth() &&
    date.getDate() === now.getDate();

  if (sameDay) {
    return date.toLocaleTimeString('es-ES', { hour: '2-digit', minute: '2-digit' });
  }
  return date.toLocaleDateString('es-ES', {
    weekday: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

export function formatRelativeAge(unixTs: number | null | undefined, nowUnix: number): string {
  if (!unixTs || unixTs <= 0) return 'nunca';
  const diff = Math.max(0, nowUnix - unixTs);
  if (diff < 45) return 'ahora';
  const mins = Math.floor(diff / 60);
  if (mins < 60) return `hace ${mins}m`;
  const hours = Math.floor(mins / 60);
  if (hours < 24) return `hace ${hours}h`;
  const days = Math.floor(hours / 24);
  return `hace ${days}d`;
}

export function formatTokens(tokens: number): string {
  if (tokens >= 1_000_000) return `${(tokens / 1_000_000).toFixed(1)}M`;
  if (tokens >= 1_000) return `${(tokens / 1_000).toFixed(1)}K`;
  return String(tokens);
}

export function getQuotaTone(remainingPercent: number, paceStatus?: string) {
  if (paceStatus === 'renewed') {
    return {
      bar: 'bg-sky-400',
      text: 'text-sky-300',
      badge: 'bg-sky-500/15 text-sky-300 border-sky-500/30',
    };
  }
  if (remainingPercent <= 15) {
    return {
      bar: 'bg-rose-500',
      text: 'text-rose-400',
      badge: 'bg-rose-500/15 text-rose-300 border-rose-500/30',
    };
  }
  if (remainingPercent <= 40 || paceStatus === 'fast') {
    return {
      bar: 'bg-amber-400',
      text: 'text-amber-300',
      badge: 'bg-amber-500/15 text-amber-300 border-amber-500/30',
    };
  }
  if (paceStatus === 'surplus') {
    return {
      bar: 'bg-cyan-400',
      text: 'text-cyan-300',
      badge: 'bg-cyan-500/15 text-cyan-300 border-cyan-500/30',
    };
  }
  return {
    bar: 'bg-emerald-400',
    text: 'text-emerald-300',
    badge: 'bg-emerald-500/15 text-emerald-300 border-emerald-500/30',
  };
}
