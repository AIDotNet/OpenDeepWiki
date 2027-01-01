import { readFileSync } from "node:fs";
import path from "node:path";
import vm from "node:vm";
import { describe, expect, it } from "vitest";

const EMBED_SCRIPT_PATH = path.resolve(__dirname, "../../../public/embed.js");
const EMBED_SCRIPT_SOURCE = readFileSync(EMBED_SCRIPT_PATH, "utf8");

interface EmbedHelpers {
  escapeHtml: (text: unknown) => string;
  sanitizeUrl: (rawUrl: unknown) => string | null;
  sanitizeIconUrl: (rawUrl: unknown) => string | null;
  formatMarkdown: (text: unknown) => string;
}

interface ParsedTag {
  tagName: string;
  attrs: Record<string, string>;
}

/**
 * Minimal HTML start-tag attribute parser so security assertions verify real
 * attribute boundaries in both jsdom (Vitest) and headless JS runtimes (Bun).
 */
function parseStartTags(html: string): ParsedTag[] {
  const tags: ParsedTag[] = [];
  const tagRegex = /<([a-zA-Z][a-zA-Z0-9-]*)(\s[^>]*?)?\/?>/g;
  let match: RegExpExecArray | null;

  while ((match = tagRegex.exec(html)) !== null) {
    const tagName = match[1].toLowerCase();
    const attrSource = match[2] ?? "";
    const attrs: Record<string, string> = {};
    const attrRegex =
      /([^\s=/>"'`]+)(?:\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s"'=<>`]+)))?/g;
    let attrMatch: RegExpExecArray | null;

    while ((attrMatch = attrRegex.exec(attrSource)) !== null) {
      const name = attrMatch[1].toLowerCase();
      const value = attrMatch[2] ?? attrMatch[3] ?? attrMatch[4] ?? "";
      attrs[name] = value;
    }

    tags.push({ tagName, attrs });
  }

  return tags;
}

function assertNoEventHandlerAttributes(html: string): void {
  const tags = parseStartTags(html);
  for (const tag of tags) {
    for (const attrName of Object.keys(tag.attrs)) {
      expect(attrName.startsWith("on")).toBe(false);
    }
  }

  if (typeof DOMParser !== "undefined") {
    const doc = new DOMParser().parseFromString(`<div>${html}</div>`, "text/html");
    for (const el of Array.from(doc.body.querySelectorAll("*"))) {
      for (const attr of Array.from(el.attributes)) {
        expect(attr.name.toLowerCase().startsWith("on")).toBe(false);
      }
    }
  }
}

function loadEmbedHelpers(): EmbedHelpers {
  const moduleObj: { exports: Partial<EmbedHelpers> } = { exports: {} };
  const context = vm.createContext({
    module: moduleObj,
    exports: moduleObj.exports,
    URL,
    console,
  });

  vm.runInContext(EMBED_SCRIPT_SOURCE, context);
  return moduleObj.exports as EmbedHelpers;
}

class MockElement {
  tagName: string;
  id = "";
  className = "";
  value = "";
  disabled = false;
  selected = false;
  scrollHeight = 0;
  scrollTop = 0;
  offsetWidth = 400;
  attributes: Record<string, string> = {};
  children: MockElement[] = [];
  parent: MockElement | null = null;
  style: Record<string, string> = { cssText: "" };
  private _innerHTML = "";
  private _textContent = "";

  constructor(tagName: string) {
    this.tagName = tagName.toLowerCase();
  }

  get innerHTML(): string {
    return this._innerHTML;
  }

  set innerHTML(val: string) {
    this._innerHTML = String(val);
    this._textContent = this._innerHTML;
  }

  get textContent(): string {
    return this._textContent;
  }

  set textContent(val: string) {
    const text = val === null || val === undefined ? "" : String(val);
    this._textContent = text;
    // Mirror real browser Element.textContent -> innerHTML behavior:
    // escapes &, <, > but NOT " or ' (the root cause in #431).
    this._innerHTML = text
      .replace(/&/g, "&amp;")
      .replace(/</g, "&lt;")
      .replace(/>/g, "&gt;");
  }

  setAttribute(name: string, value: string): void {
    const str = String(value);
    this.attributes[name] = str;
    if (name === "id") this.id = str;
    if (name === "value") this.value = str;
  }

  getAttribute(name: string): string | null {
    return Object.prototype.hasOwnProperty.call(this.attributes, name)
      ? this.attributes[name]
      : null;
  }

  appendChild(child: MockElement): MockElement {
    child.parent = this;
    this.children.push(child);
    return child;
  }

  remove(): void {
    if (!this.parent) return;
    const idx = this.parent.children.indexOf(this);
    if (idx !== -1) this.parent.children.splice(idx, 1);
    this.parent = null;
  }

  addEventListener(): void {
    // no-op for headless test
  }

  removeEventListener(): void {
    // no-op for headless test
  }

  focus(): void {
    // no-op for headless test
  }

  findAll(predicate: (el: MockElement) => boolean): MockElement[] {
    const results: MockElement[] = [];
    for (const child of this.children) {
      if (predicate(child)) results.push(child);
      results.push(...child.findAll(predicate));
    }
    return results;
  }

  querySelector(selector: string): MockElement | null {
    return this.querySelectorAll(selector)[0] ?? null;
  }

  querySelectorAll(selector: string): MockElement[] {
    if (selector === '[data-role="assistant"]') {
      return this.findAll((el) => el.getAttribute("data-role") === "assistant");
    }
    if (selector === '[style*="text-align: center"]') {
      return this.findAll((el) => (el.style.cssText || "").includes("text-align: center"));
    }
    return [];
  }
}

interface WidgetHarnessOptions {
  iconUrl?: string;
  appName?: string;
  availableModels?: string[];
  assistantReply?: string;
}

async function runEmbedWidget(options: WidgetHarnessOptions) {
  const head = new MockElement("head");
  const body = new MockElement("body");
  const scriptEl = new MockElement("script");
  scriptEl.setAttribute("data-app-id", "app_test");
  if (options.iconUrl !== undefined) {
    scriptEl.setAttribute("data-icon", options.iconUrl);
  }
  const scriptWithSrc = Object.assign(scriptEl, {
    src: "https://wiki.example.com/embed.js",
  });

  const doc = {
    currentScript: scriptWithSrc,
    readyState: "complete",
    head,
    body,
    createElement(tag: string) {
      return new MockElement(tag);
    },
    getElementById(id: string): MockElement | null {
      return (
        body.findAll((el) => el.id === id)[0] ??
        head.findAll((el) => el.id === id)[0] ??
        null
      );
    },
    addEventListener() {
      // no-op
    },
    removeEventListener() {
      // no-op
    },
  };

  const encoder = new TextEncoder();
  const ssePayload =
    `data: ${JSON.stringify({ type: "content", data: options.assistantReply ?? "" })}\n\n` +
    `data: ${JSON.stringify({ type: "done", data: {} })}\n\n`;

  const mockFetch = async (url: string) => {
    if (url.includes("/api/v1/embed/config")) {
      return {
        ok: true,
        status: 200,
        json: async () => ({
          valid: true,
          appName: options.appName ?? "Wiki Assistant",
          defaultModel: options.availableModels?.[0] ?? "gpt-4o",
          availableModels: options.availableModels ?? ["gpt-4o"],
        }),
      };
    }

    let readCount = 0;
    return {
      ok: true,
      status: 200,
      body: {
        getReader() {
          return {
            async read() {
              if (readCount === 0) {
                readCount += 1;
                return { done: false, value: encoder.encode(ssePayload) };
              }
              return { done: true, value: undefined };
            },
          };
        },
      },
    };
  };

  const win: {
    innerWidth: number;
    OpenDeepWiki?: {
      open: () => void;
      close: () => void;
      toggle: () => void;
      sendMessage: (content: string) => void;
    };
  } = { innerWidth: 1280 };

  const context = vm.createContext({
    window: win,
    document: doc,
    fetch: mockFetch,
    TextDecoder,
    URL,
    encodeURIComponent,
    console: { log() {}, error() {}, warn() {} },
    setTimeout,
    clearTimeout,
  });

  vm.runInContext(EMBED_SCRIPT_SOURCE, context);

  // Flush microtasks for validateAndGetConfig()
  await new Promise((resolve) => setTimeout(resolve, 10));

  if (options.assistantReply !== undefined) {
    win.OpenDeepWiki?.sendMessage("Hello");
    await new Promise((resolve) => setTimeout(resolve, 20));
  }

  return { doc, body, win };
}

describe("web/public/embed.js security", () => {
  describe("end-to-end widget rendering", () => {
    it("prevents attribute injection for the exact #431 reproduction payload", async () => {
      const payload =
        'See [the docs](https://example.com/"onmouseover="console.log(document.cookie)"x=")';
      const { doc } = await runEmbedWidget({ assistantReply: payload });

      const messagesContainer = doc.getElementById("odw-messages");
      const assistantMessages = messagesContainer?.querySelectorAll('[data-role="assistant"]') ?? [];
      expect(assistantMessages.length).toBeGreaterThan(0);

      const renderedHtml = assistantMessages[assistantMessages.length - 1].innerHTML;
      assertNoEventHandlerAttributes(renderedHtml);
      expect(renderedHtml).not.toContain('"onmouseover=');
      expect(renderedHtml).toContain("&quot;x=&quot;)");

      const anchors = parseStartTags(renderedHtml).filter((t) => t.tagName === "a");
      for (const anchor of anchors) {
        expect(anchor.attrs.href).toMatch(/^https?:\/\//i);
        expect(anchor.attrs.rel).toBe("noopener noreferrer");
        expect(anchor.attrs.target).toBe("_blank");
        expect(anchor.attrs.onmouseover).toBeUndefined();
      }
    });

    it("blocks javascript:, data:, and vbscript: links in streamed assistant replies", async () => {
      const payload = [
        "[click1](javascript:alert(1))",
        "[click2](JaVaScRiPt:alert(1))",
        "[click3](  java\tscript:alert(1))",
        "[click4](data:text/html,<script>alert(1)</script>)",
        "[click5](vbscript:msgbox(1))",
      ].join("\n");

      const { doc } = await runEmbedWidget({ assistantReply: payload });
      const messagesContainer = doc.getElementById("odw-messages");
      const assistantMessages = messagesContainer?.querySelectorAll('[data-role="assistant"]') ?? [];
      const renderedHtml = assistantMessages[assistantMessages.length - 1].innerHTML;

      const anchors = parseStartTags(renderedHtml).filter((t) => t.tagName === "a");
      expect(anchors).toHaveLength(0);
      expect(renderedHtml).not.toMatch(/href\s*=/i);
      expect(renderedHtml).not.toContain("<script>");
      assertNoEventHandlerAttributes(renderedHtml);
    });

    it("escapes appName, model names, and sanitizes data-icon URLs", async () => {
      const { doc, body, win } = await runEmbedWidget({
        iconUrl: 'https://example.com/icon.png"onerror="alert(1)',
        appName: '<img src=x onerror="alert(1)">',
        availableModels: ["model-a", "<script>alert(1)</script>"],
      });

      const ball = doc.getElementById("odw-floating-ball");
      expect(ball).not.toBeNull();
      const initialBallHtml = ball?.innerHTML ?? "";
      assertNoEventHandlerAttributes(initialBallHtml);
      expect(initialBallHtml).not.toContain('"onerror=');

      // Open and close the panel to verify togglePanel() also uses sanitized icon HTML
      win.OpenDeepWiki?.toggle();
      win.OpenDeepWiki?.toggle();
      const toggledBallHtml = ball?.innerHTML ?? "";
      assertNoEventHandlerAttributes(toggledBallHtml);
      expect(toggledBallHtml).not.toContain('"onerror=');

      const allElements = body.findAll(() => true);
      for (const el of allElements) {
        assertNoEventHandlerAttributes(el.innerHTML);
        expect(el.innerHTML).not.toContain("<script>");
      }

      const unsafeIconRun = await runEmbedWidget({
        iconUrl: "javascript:alert(1)",
      });
      const fallbackBall = unsafeIconRun.doc.getElementById("odw-floating-ball");
      expect(fallbackBall?.innerHTML).not.toContain("<img");
      expect(fallbackBall?.innerHTML).not.toContain("javascript:");
    });
  });

  describe("escapeHtml", () => {
    it("escapes all 5 HTML-sensitive characters and handles nullish/non-string inputs", () => {
      const { escapeHtml } = loadEmbedHelpers();

      expect(escapeHtml(`<img src=x onerror="alert('xss')"> & test`)).toBe(
        "&lt;img src=x onerror=&quot;alert(&#39;xss&#39;)&quot;&gt; &amp; test"
      );
      expect(escapeHtml(null)).toBe("");
      expect(escapeHtml(undefined)).toBe("");
      expect(escapeHtml(42)).toBe("42");
    });
  });

  describe("sanitizeUrl & sanitizeIconUrl", () => {
    it("allows only valid http/https URLs and rejects dangerous schemes or control chars", () => {
      const { sanitizeUrl, sanitizeIconUrl } = loadEmbedHelpers();

      expect(sanitizeUrl("https://example.com/docs?a=1&b=2#sec")).toBe(
        "https://example.com/docs?a=1&b=2#sec"
      );
      expect(sanitizeUrl("  http://example.org/path  ")).toBe(
        "http://example.org/path"
      );

      const rejectedUrls = [
        "javascript:alert(1)",
        "JaVaScRiPt:alert(1)",
        "  java\tscript:alert(1)",
        "java\nscript:alert(1)",
        "java\rscript:alert(1)",
        "\u0000javascript:alert(1)",
        "&#106;avascript:alert(1)",
        "data:text/html,<script>alert(1)</script>",
        "vbscript:msgbox(1)",
        "file:///etc/passwd",
        "//evil.com/phish",
        "/relative/path",
        "http:example.com",
        "https://example.com/a\u0000b",
        "https://example.com/a\u007fb",
        "",
        null,
        undefined,
      ];

      for (const candidate of rejectedUrls) {
        expect(sanitizeUrl(candidate)).toBeNull();
      }

      expect(sanitizeIconUrl("https://example.com/icon.png")).toBe(
        "https://example.com/icon.png"
      );
      expect(sanitizeIconUrl("/assets/icon.png")).toBe("/assets/icon.png");
      expect(sanitizeIconUrl("./icon.png")).toBe("./icon.png");
      expect(sanitizeIconUrl("//evil.com/icon.png")).toBeNull();
      expect(sanitizeIconUrl("javascript:alert(1)")).toBeNull();
      expect(sanitizeIconUrl("data:image/svg+xml,<svg onload=alert(1)>")).toBeNull();
    });
  });

  describe("formatMarkdown", () => {
    it("renders safe http/https links with escaped attributes and rel=noopener noreferrer", () => {
      const { formatMarkdown } = loadEmbedHelpers();

      const html = formatMarkdown(
        "Check [Docs](https://example.com/docs?a=1&b=2#sec) and [HTTP](http://example.org/path) and [O'Reilly](https://en.wikipedia.org/wiki/O'Reilly)"
      );

      expect(html).toContain(
        '<a href="https://example.com/docs?a=1&amp;b=2#sec" target="_blank" rel="noopener noreferrer"'
      );
      expect(html).toContain(">Docs</a>");
      expect(html).toContain(
        '<a href="http://example.org/path" target="_blank" rel="noopener noreferrer"'
      );
      expect(html).toContain(">HTTP</a>");
      expect(html).toContain(
        '<a href="https://en.wikipedia.org/wiki/O&#39;Reilly" target="_blank" rel="noopener noreferrer"'
      );
      assertNoEventHandlerAttributes(html);
    });

    it("neutralizes double-quote and single-quote attribute breakout attempts in link targets", () => {
      const { formatMarkdown } = loadEmbedHelpers();

      const doubleQuotePayload =
        'See [the docs](https://example.com/"onmouseover="console.log(document.cookie)"x=")';
      const doubleQuoteHtml = formatMarkdown(doubleQuotePayload);
      assertNoEventHandlerAttributes(doubleQuoteHtml);
      expect(doubleQuoteHtml).not.toContain('"onmouseover=');
      expect(doubleQuoteHtml).toContain("&quot;x=&quot;)");

      const singleQuotePayload =
        "See [the docs](https://example.com/'onmouseover='alert(1)'x=')";
      const singleQuoteHtml = formatMarkdown(singleQuotePayload);
      assertNoEventHandlerAttributes(singleQuoteHtml);
      expect(singleQuoteHtml).not.toContain("'onmouseover=");
      expect(singleQuoteHtml).toContain("&#39;x=&#39;)");
    });

    it("does not emit anchor tags for javascript:, data:, vbscript:, entity-encoded, or control-char URLs", () => {
      const { formatMarkdown } = loadEmbedHelpers();

      const payloads = [
        "[click](javascript:alert(1))",
        "[click](JaVaScRiPt:alert(1))",
        "[click](  java\tscript:alert(1))",
        "[click](java\nscript:alert(1))",
        "[click](&#106;avascript:alert(1))",
        "[click](data:text/html,<script>alert(1)</script>)",
        "[click](vbscript:msgbox(1))",
        "[click](//evil.com/path)",
        "[click](https://example.com/`code`)",
      ];

      for (const payload of payloads) {
        const html = formatMarkdown(payload);
        expect(parseStartTags(html).filter((t) => t.tagName === "a")).toHaveLength(0);
        expect(html).not.toMatch(/href\s*=/i);
        expect(html).toContain("click");
        assertNoEventHandlerAttributes(html);
      }
    });

    it("escapes HTML tags and quotes in plain text, link labels, inline code, and fenced code blocks without double-escaping", () => {
      const { formatMarkdown } = loadEmbedHelpers();

      const input = [
        'Text with <img src=x onerror=alert(1)> and "quoted" & \'single\'',
        "Inline `<script>alert(1)</script>` and `[x](https://example.com)`",
        "```html\n<a href=\"x\" onclick='y'>[not a link](https://example.com) $&</a>\n```",
        "[<b>unsafe</b>](javascript:alert(1))",
        "[**bold**](javascript:alert(1))",
      ].join("\n");

      const html = formatMarkdown(input);
      assertNoEventHandlerAttributes(html);
      expect(html).not.toContain("<img");
      expect(html).not.toContain("<script>");
      expect(html).toContain("&lt;img src=x onerror=alert(1)&gt;");
      expect(html).toContain("&quot;quoted&quot; &amp; &#39;single&#39;");
      expect(html).toContain("&lt;script&gt;alert(1)&lt;/script&gt;");
      expect(html).toContain("[not a link](https://example.com) $&amp;");
      expect(html).toContain("&lt;b&gt;unsafe&lt;/b&gt;");
      expect(html).not.toContain("&amp;lt;b&amp;gt;");
      expect(html).toContain("<strong>bold</strong>");
      expect(parseStartTags(html).filter((t) => t.tagName === "a")).toHaveLength(0);
    });

    it("preserves markdown links with inline formatting in labels, asterisks in URLs, and resists placeholder collisions", () => {
      const { formatMarkdown } = loadEmbedHelpers();

      const html = formatMarkdown(
        "ODWPH0END Read [**bold** `api`](https://example.com/a*b*c?x=1&y=2) ODWPHX0END"
      );
      const anchors = parseStartTags(html).filter((t) => t.tagName === "a");
      expect(anchors).toHaveLength(1);
      expect(anchors[0].attrs.href).toBe("https://example.com/a*b*c?x=1&amp;y=2");
      expect(html).toContain("<strong>bold</strong>");
      expect(html).toContain("<code");
      expect(html).toContain("ODWPH0END");
      expect(html).toContain("ODWPHX0END");
      expect(html).not.toContain("<em>");
    });
  });
});
