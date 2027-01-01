function compact(text) {
  return text.normalize('NFKC').replace(/[\p{White_Space}\p{P}]/gu, '');
}

function objectiveText(text) {
  return compact(text).replace(/[0-9]/g, '');
}

export function createStepMatcher(guide) {
  const title = compact(guide.title);
  const instructions = guide.steps.map(step => ({ number: step.number, text: objectiveText(step.instruction) }));
  const stepNumbers = new Set(instructions.map(step => step.number));
  const owners = new Map();

  // Only distinctive phrases can move the window. Common NPCs and locations are ambiguous.
  for (const { number, text } of instructions) {
    for (let length = 5; length <= 12 && length <= text.length; length++) {
      for (let start = 0; start + length <= text.length; start++) {
        const phrase = text.slice(start, start + length);
        if (!owners.has(phrase)) owners.set(phrase, number);
        else if (owners.get(phrase) !== number) owners.set(phrase, null);
      }
    }
  }

  return trackerText => {
    const lines = trackerText.split(/\r?\n/u);
    const start = lines.findIndex(line => compact(line).includes(title));
    if (start === -1) return null;
    const scope = lines.slice(start, start + 4).join('\n').normalize('NFKC').replace(/[\t ]/g, '');
    const numbered = [...scope.matchAll(/(?:第\s*(\d{1,3})\s*步|步骤\s*[:：]?\s*(\d{1,3})(?!\d)(?!\s*[-–—~至到]\s*\d))/gu)]
      .map(match => Number(match[1] ?? match[2]));
    if (numbered.length) {
      const distinct = new Set(numbered);
      const number = numbered[0];
      return distinct.size === 1 && stepNumbers.has(number) ? number : null;
    }

    const text = objectiveText(scope).replace(objectiveText(guide.title), '');
    const scores = new Map();
    for (let length = 5; length <= 12 && length <= text.length; length++) {
      for (let index = 0; index + length <= text.length; index++) {
        const owner = owners.get(text.slice(index, index + length));
        if (owner != null) scores.set(owner, length);
      }
    }
    const ranked = [...scores].sort((a, b) => b[1] - a[1]);
    if (!ranked.length) return null;
    const [[number, score], runnerUp] = ranked;
    return score >= (runnerUp ? runnerUp[1] + 3 : 6) ? number : null;
  };
}
