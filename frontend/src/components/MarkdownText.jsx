// Groq answers use light markdown (bullet lists, numbered lists, **bold**, headings, tables) —
// render it instead of dumping raw '*', '-', '#' or '|' characters as plain text.
function renderInline(text) {
  return text.split(/(\*\*[^*]+\*\*)/g).map((part, i) =>
    part.startsWith('**') && part.endsWith('**')
      ? <strong key={i}>{part.slice(2, -2)}</strong>
      : <span key={i}>{part}</span>
  );
}

const isTableLine = (l) => /^\|.*\|$/.test(l);
const isSeparator = (l) => /^\|?\s*:?-{2,}:?\s*(\|\s*:?-{2,}:?\s*)*\|?$/.test(l);
const splitRow = (l) => l.replace(/^\|/, '').replace(/\|$/, '').split('|').map((c) => c.trim());

export default function MarkdownText({ text, className = '' }) {
  if (!text) return null;

  const lines = text.split('\n').map((l) => l.trim());
  const blocks = [];
  let bullets = [];
  let numbers = [];
  let table = [];

  const flushLists = () => {
    if (bullets.length) {
      blocks.push(<ul key={blocks.length} className="list-disc pl-4 space-y-0.5 my-1">{bullets}</ul>);
      bullets = [];
    }
    if (numbers.length) {
      blocks.push(<ol key={blocks.length} className="list-decimal pl-4 space-y-0.5 my-1">{numbers}</ol>);
      numbers = [];
    }
  };

  const flushTable = () => {
    if (!table.length) return;
    const rows = table.filter((r) => !isSeparator(r)).map(splitRow);
    const hasHeader = table.length > 1 && isSeparator(table[1]);
    const [head, ...body] = hasHeader ? rows : [null, ...rows];
    blocks.push(
      <div key={blocks.length} className="my-2 overflow-x-auto">
        <table className="w-full border-collapse text-sm">
          {head && (
            <thead>
              <tr>
                {head.map((c, i) => (
                  <th key={i} className="border border-gray-300 bg-gray-100 px-2 py-1 text-left font-semibold">
                    {renderInline(c)}
                  </th>
                ))}
              </tr>
            </thead>
          )}
          <tbody>
            {body.map((r, ri) => (
              <tr key={ri}>
                {r.map((c, ci) => (
                  <td key={ci} className="border border-gray-300 px-2 py-1 align-top">{renderInline(c)}</td>
                ))}
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    );
    table = [];
  };

  lines.forEach((line, i) => {
    if (isTableLine(line)) {
      flushLists();
      table.push(line);
      return;
    }
    flushTable();

    if (/^[-*•]\s+/.test(line)) {
      numbers.length && flushLists();
      bullets.push(<li key={i}>{renderInline(line.replace(/^[-*•]\s+/, ''))}</li>);
    } else if (/^\d+[.)]\s+/.test(line)) {
      bullets.length && flushLists();
      numbers.push(<li key={i}>{renderInline(line.replace(/^\d+[.)]\s+/, ''))}</li>);
    } else if (line === '') {
      flushLists();
    } else if (/^#{1,4}\s+/.test(line)) {
      flushLists();
      blocks.push(
        <p key={blocks.length} className="mt-2 mb-1 font-semibold first:mt-0">
          {renderInline(line.replace(/^#{1,4}\s+/, ''))}
        </p>
      );
    } else {
      flushLists();
      blocks.push(<p key={blocks.length} className="my-1 first:mt-0 last:mb-0">{renderInline(line)}</p>);
    }
  });
  flushLists();
  flushTable();

  return <div className={className}>{blocks}</div>;
}
