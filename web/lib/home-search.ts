import type { RepositoryItemResponse } from "@/types/repository";
import { buildRepoBasePath } from "@/lib/repo-route";

export interface ParsedRepoTarget {
  owner: string;
  repo: string;
  path: string;
  displayLabel: string;
}

const SLUG_SEGMENT = /^[A-Za-z0-9_.-]+$/;

function sanitizeSegment(raw: string): string {
  return raw.replace(/\.git$/i, "").trim();
}

/**
 * Detect whether a homepage search query is a Git repository URL
 * (HTTPS or SSH) or an explicit `owner/repo` slug.
 */
export function parseRepoSearchTarget(input: string): ParsedRepoTarget | null {
  const trimmed = input.trim();
  if (!trimmed || /\s/.test(trimmed)) {
    return null;
  }

  // SSH format: git@github.com:owner/repo.git
  const sshMatch = trimmed.match(/^git@[^:]+:([^/]+)\/([^/]+?)(?:\.git)?\/?$/i);
  if (sshMatch) {
    const owner = sanitizeSegment(sshMatch[1] ?? "");
    const repo = sanitizeSegment(sshMatch[2] ?? "");
    if (owner && repo && SLUG_SEGMENT.test(owner) && SLUG_SEGMENT.test(repo)) {
      return {
        owner,
        repo,
        path: buildRepoBasePath(owner, repo),
        displayLabel: `${owner}/${repo}`,
      };
    }
    return null;
  }

  // HTTP(S) URL format: https://github.com/owner/repo(/...)
  if (/^https?:\/\//i.test(trimmed)) {
    try {
      const url = new URL(trimmed);
      const segments = url.pathname
        .split("/")
        .map((segment) => segment.trim())
        .filter(Boolean);
      if (segments.length >= 2) {
        const owner = sanitizeSegment(segments[0] ?? "");
        const repo = sanitizeSegment(segments[1] ?? "");
        if (owner && repo && SLUG_SEGMENT.test(owner) && SLUG_SEGMENT.test(repo)) {
          return {
            owner,
            repo,
            path: buildRepoBasePath(owner, repo),
            displayLabel: `${owner}/${repo}`,
          };
        }
      }
    } catch {
      return null;
    }
    return null;
  }

  // Direct `owner/repo` slug (e.g. `vercel/next.js`)
  const parts = trimmed.replace(/^\/+|\/+$/g, "").split("/");
  if (parts.length === 2) {
    const owner = sanitizeSegment(parts[0] ?? "");
    const repo = sanitizeSegment(parts[1] ?? "");
    if (
      owner.length >= 1 &&
      repo.length >= 1 &&
      SLUG_SEGMENT.test(owner) &&
      SLUG_SEGMENT.test(repo) &&
      !owner.includes(".")
    ) {
      return {
        owner,
        repo,
        path: buildRepoBasePath(owner, repo),
        displayLabel: `${owner}/${repo}`,
      };
    }
  }

  return null;
}

/**
 * Filter predicate matching repositories against free text, `org/repo`,
 * primary language, source location, or pasted Git URLs.
 */
export function matchesRepositoryKeyword(
  repository: RepositoryItemResponse,
  keyword: string
): boolean {
  const query = keyword.trim().toLowerCase();
  if (!query) {
    return true;
  }

  const parsedTarget = parseRepoSearchTarget(keyword);
  if (parsedTarget) {
    const targetOwner = parsedTarget.owner.toLowerCase();
    const targetRepo = parsedTarget.repo.toLowerCase();
    if (
      repository.orgName.toLowerCase().includes(targetOwner) &&
      repository.repoName.toLowerCase().includes(targetRepo)
    ) {
      return true;
    }
  }

  const fullName = `${repository.orgName}/${repository.repoName}`.toLowerCase();
  if (fullName.includes(query)) {
    return true;
  }

  if (repository.primaryLanguage?.toLowerCase().includes(query)) {
    return true;
  }

  const source = (repository.sourceLocation || repository.gitUrl || "").toLowerCase();
  return source.includes(query);
}

/**
 * Format a Git URL or source location cleanly for card display.
 */
export function formatRepositoryLocation(rawLocation: string | undefined): string {
  if (!rawLocation) {
    return "";
  }

  return rawLocation
    .trim()
    .replace(/^https?:\/\//i, "")
    .replace(/\.git$/i, "")
    .replace(/\/+$/, "");
}

/**
 * Pick top featured repositories for the homepage spotlight section.
 */
export function selectFeaturedRepositories(
  repositories: RepositoryItemResponse[],
  limit = 3
): RepositoryItemResponse[] {
  const completed = repositories.filter((repo) => repo.statusName === "Completed");
  const pool = completed.length >= limit ? completed : repositories;

  return [...pool]
    .sort((a, b) => {
      const starDiff = (b.starCount ?? 0) - (a.starCount ?? 0);
      if (starDiff !== 0) return starDiff;
      return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
    })
    .slice(0, limit);
}

export const LANGUAGE_DOT_COLORS: Record<string, string> = {
  TypeScript: "bg-blue-500",
  JavaScript: "bg-amber-400",
  Python: "bg-emerald-500",
  Java: "bg-orange-500",
  "C#": "bg-violet-500",
  Go: "bg-cyan-500",
  Rust: "bg-orange-600",
  C: "bg-slate-400",
  "C++": "bg-pink-500",
  PHP: "bg-indigo-500",
  Ruby: "bg-rose-500",
  Swift: "bg-orange-500",
  Kotlin: "bg-purple-500",
  Scala: "bg-red-500",
  Shell: "bg-teal-500",
  Vue: "bg-emerald-500",
  HTML: "bg-orange-500",
  CSS: "bg-sky-500",
  Dart: "bg-sky-400",
};

export function getLanguageDotColor(language?: string | null): string {
  if (!language) return "bg-muted-foreground/50";
  return LANGUAGE_DOT_COLORS[language] ?? "bg-teal-500";
}

const ORG_BADGE_TONES = [
  "bg-teal-500/12 text-teal-700 ring-teal-500/20 dark:text-teal-300",
  "bg-sky-500/12 text-sky-700 ring-sky-500/20 dark:text-sky-300",
  "bg-amber-500/12 text-amber-700 ring-amber-500/20 dark:text-amber-300",
  "bg-violet-500/12 text-violet-700 ring-violet-500/20 dark:text-violet-300",
  "bg-rose-500/12 text-rose-700 ring-rose-500/20 dark:text-rose-300",
  "bg-emerald-500/12 text-emerald-700 ring-emerald-500/20 dark:text-emerald-300",
  "bg-indigo-500/12 text-indigo-700 ring-indigo-500/20 dark:text-indigo-300",
  "bg-cyan-500/12 text-cyan-700 ring-cyan-500/20 dark:text-cyan-300",
] as const;

export function getOrgInitials(orgName: string): string {
  const cleaned = orgName.replace(/[-_/]/g, " ").trim();
  const parts = cleaned.split(/\s+/).filter(Boolean);
  if (parts.length >= 2) {
    return `${parts[0]![0]}${parts[1]![0]}`.toUpperCase();
  }
  return cleaned.slice(0, 2).toUpperCase() || "?";
}

export function getOrgBadgeTone(orgName: string): string {
  let hash = 0;
  for (let i = 0; i < orgName.length; i += 1) {
    hash = (hash * 31 + orgName.charCodeAt(i)) >>> 0;
  }
  return ORG_BADGE_TONES[hash % ORG_BADGE_TONES.length];
}
