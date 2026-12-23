// PreToolUse hook of Claude Code for the Bash and PowerShell tools: refuses a command that runs `python3` (the alias
// of the Microsoft Store, which opens a window) or a Python that reads its script from standard input (`python -`, or
// `python` with no script), which waits for ever when nothing writes to it. `python file.py`, `python -c` and
// `python -m` pass. Exit 2 refuses the call and shows the reason; anything unexpected lets the call through.
// `node refuse-stdin-python.js --test` runs the cases at the end.

// The text of a command without its heredoc bodies and its quoted prose, so that a commit message may name python3.
function commandText(command) {
  let text = command.replace(/\r/g, "");
  text = text.replace(/<<-?\s*(["']?)([A-Za-z_]\w*)\1([^\n]*)\n(?:[\s\S]*?\n)??[ \t]*\2(?=[\s)"'`;]|$)/g, " <HEREDOC $3\n");
  text = text.replace(/@'\n[\s\S]*?\n'@|@"\n[\s\S]*?\n"@/g, "QUOTED");
  const inner = [];
  text = text.replace(/'([^']*)'|"((?:\\.|[^"\\])*)"/g, (whole, single, double) => {
    const body = single !== undefined ? single : double;
    if (/^[\w:/\\.-]+$/.test(body)) {
      return body;
    }
    if (double !== undefined && body.includes("$(")) {
      inner.push(body.slice(body.indexOf("$(") + 2));
    }
    return "QUOTED";
  });
  return [text.replace(/(^|\s)#[^\n]*/g, "$1"), ...inner].join("\n");
}

// Why a command is refused, or null.
function refusal(command) {
  const parts = commandText(command).split(/\n|;|&&|\|\|?|\$\(|[(){}`]|(?<![<>\d])&(?!>)/);
  for (const part of parts) {
    const words = part.replace(/\d?[<>]+&?\s*\S+/g, " ").trim().split(/\s+/).filter(Boolean);
    let at = 0;
    while (
      at < words.length &&
      (/^(\w+=.*|&|if|then|else|do|while|until|!|time|env|exec|nohup|command|xargs|timeout|\d+[smh]?)$/.test(words[at]) ||
        (at > 0 && /^(timeout|xargs|env)$/.test(words[0]) && words[at].startsWith("-")))
    ) {
      at++;
    }
    const program = (words[at] || "").replace(/\\/g, "/").split("/").pop().toLowerCase();
    if (/^python3(\.\d+)?(\.exe)?$/.test(program)) {
      return "python3 is the Microsoft Store alias on this machine: use `python <file>`.";
    }
    if (!/^(python|py)(\.exe)?$/.test(program)) {
      continue;
    }
    let next = at + 1;
    while (next < words.length && /^-[A-Za-z0-9-]/.test(words[next]) && !/^-(c|m|V|h|-version|-help)/.test(words[next])) {
      next += /^-[XW]$/.test(words[next]) ? 2 : 1;
    }
    if (next >= words.length || words[next] === "-") {
      return "Python would read its script from standard input and can wait for ever: write the script to a file and run `python <file>`.";
    }
  }
  return null;
}

function test() {
  const refused = [
    "python -",
    "python - <<'EOF'\nprint(1)\nEOF",
    "python <<EOF\nprint(1)\nEOF",
    "cd /d/x && python - file.txt < a.py",
    "cat a.py | python -",
    "cat a.py | python",
    "python -I - <<'E'\n1\nE",
    "python -X utf8 -",
    "python.exe -",
    '"C:/Python310/python.exe" - x',
    "timeout 60 python - <<'EOF'\n1\nEOF",
    "X=1 python -",
    'v="$(python - <<EOF\n1\nEOF\n)"',
    "v=$(python -)",
    "if python -; then echo; fi",
    "python3 a.py",
    "python3",
    "/usr/bin/python3 -c 'print(1)'",
    "echo a; python3.14 b.py",
    "& python -",
    "'print(1)' | python -",
  ];
  const passed = [
    "python a.py",
    "python D:/x/a.py - b",
    "python -I a.py < in.txt",
    "python -c 'print(1)'",
    "python -m pytest tests - x",
    "python -X utf8 a.py",
    "python --version",
    "py -3 a.py",
    "timeout 60 python a.py > a.log 2>&1",
    "which python3",
    "grep -rn 'python -' .claude | head",
    'grep "a|python3 -" file',
    "git commit -m 'never run python - or python3'",
    "git commit -F - <<'EOF'\nrefuse python -\n\npython3 is an alias\nEOF",
    "git commit -m \"$(cat <<'EOF'\npython - is refused\npython -\nEOF\n)\"",
    "cat > a.md <<'EOF'\npython -\nEOF\necho done",
    "# python -\nls",
    "ls tests/python",
    "rg python3; echo python -",
    "bash tools/python/verify-python.sh",
    "tasklist | grep -i python",
  ];
  const wrong = [...refused.filter((c) => !refusal(c)), ...passed.filter((c) => refusal(c))];
  wrong.forEach((c) => console.error("WRONG: " + JSON.stringify(c)));
  console.log(`${refused.length + passed.length - wrong.length} of ${refused.length + passed.length} cases right`);
  process.exit(wrong.length ? 1 : 0);
}

if (process.argv[2] === "--test") {
  test();
} else {
  let command = "";
  try {
    command = JSON.parse(require("fs").readFileSync(0, "utf8")).tool_input.command || "";
  } catch {
    process.exit(0);
  }
  const reason = refusal(command);
  if (reason) {
    console.error(reason);
    process.exit(2);
  }
}
