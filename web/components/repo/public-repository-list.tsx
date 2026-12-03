"use client";

import { useMemo, useState } from "react";
import Link from "next/link";
import { Skeleton } from "@/components/ui/skeleton";
import { Button } from "@/components/ui/button";
import {
  Select,
  SelectContent,
  SelectItem,
  SelectTrigger,
  SelectValue,
} from "@/components/ui/select";
import { useTranslations } from "@/hooks/use-translations";
import { PublicRepositoryCard } from "./public-repository-card";
import { RepositoryExplorerView } from "./repository-explorer-view";
import { LanguageTags } from "./language-tags";
import {
  matchesRepositoryKeyword,
  parseRepoSearchTarget,
} from "@/lib/home-search";
import type { LanguageInfo } from "@/lib/recommendation-api";
import type { RepositoryItemResponse } from "@/types/repository";
import {
  ArrowRight,
  ArrowUpDown,
  ChevronLeft,
  ChevronRight,
  GitBranch,
  LayoutGrid,
  ListTree,
  RefreshCw,
  RotateCcw,
  Search,
  XCircle,
} from "lucide-react";
import { cn } from "@/lib/utils";

type StatusFilter = "all" | "ready" | "active";
type SortOption = "default" | "stars" | "newest" | "name";

interface PublicRepositoryListProps {
  keyword: string;
  repositories: RepositoryItemResponse[];
  languages: LanguageInfo[];
  loadError?: boolean;
  refreshing?: boolean;
  onRefresh?: () => void;
  onClearKeyword?: () => void;
  className?: string;
}

const PAGE_SIZE = 12;

function RepositoryGridSkeleton() {
  return (
    <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
      {[1, 2, 3, 4, 5, 6].map((i) => (
        <div
          key={i}
          className="rounded-xl border border-border/70 bg-card/60 p-4"
        >
          <div className="space-y-3">
            <div className="flex items-start justify-between gap-3">
              <div className="flex items-center gap-2.5">
                <Skeleton className="h-9 w-9 rounded-lg" />
                <div className="space-y-1.5">
                  <Skeleton className="h-3 w-20" />
                  <Skeleton className="h-4 w-36" />
                </div>
              </div>
              <Skeleton className="h-5 w-16 rounded-full" />
            </div>
            <Skeleton className="h-4 w-48" />
            <div className="flex items-center justify-between border-t border-border/50 pt-3">
              <Skeleton className="h-3.5 w-32" />
              <Skeleton className="h-6 w-6 rounded-md" />
            </div>
          </div>
        </div>
      ))}
    </div>
  );
}

export function PublicRepositoryList({
  keyword,
  repositories,
  languages,
  loadError = false,
  refreshing = false,
  onRefresh,
  onClearKeyword,
  className,
}: PublicRepositoryListProps) {
  const t = useTranslations();
  const [selectedLanguage, setSelectedLanguage] = useState<string | null>(null);
  const [statusFilter, setStatusFilter] = useState<StatusFilter>("all");
  const [sortBy, setSortBy] = useState<SortOption>("default");
  const [viewMode, setViewMode] = useState<"grid" | "tree">("grid");
  const filterKey = `${keyword}::${selectedLanguage ?? ""}::${statusFilter}::${sortBy}::${viewMode}`;
  const [pageState, setPageState] = useState({ filterKey, page: 1 });

  const isTreeView = viewMode === "tree";
  const parsedTarget = useMemo(() => parseRepoSearchTarget(keyword), [keyword]);

  const statusCounts = useMemo(() => {
    let ready = 0;
    let active = 0;
    for (const repo of repositories) {
      if (repo.statusName === "Completed") {
        ready += 1;
      } else if (repo.statusName === "Pending" || repo.statusName === "Processing") {
        active += 1;
      }
    }
    return { all: repositories.length, ready, active };
  }, [repositories]);

  const filteredRepositories = useMemo(() => {
    const filtered = repositories.filter((repository) => {
      if (!matchesRepositoryKeyword(repository, keyword)) {
        return false;
      }

      if (selectedLanguage && repository.primaryLanguage !== selectedLanguage) {
        return false;
      }

      if (statusFilter === "ready" && repository.statusName !== "Completed") {
        return false;
      }

      if (
        statusFilter === "active" &&
        repository.statusName !== "Pending" &&
        repository.statusName !== "Processing"
      ) {
        return false;
      }

      return true;
    });

    if (sortBy === "default") {
      return filtered;
    }

    return [...filtered].sort((a, b) => {
      if (sortBy === "stars") {
        const diff = (b.starCount ?? 0) - (a.starCount ?? 0);
        if (diff !== 0) return diff;
        return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
      }
      if (sortBy === "newest") {
        return new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime();
      }
      return `${a.orgName}/${a.repoName}`.localeCompare(
        `${b.orgName}/${b.repoName}`,
        undefined,
        { sensitivity: "base" }
      );
    });
  }, [keyword, repositories, selectedLanguage, statusFilter, sortBy]);

  const total = filteredRepositories.length;
  const totalPages = isTreeView ? 1 : Math.max(1, Math.ceil(total / PAGE_SIZE));
  const rawPage = pageState.filterKey === filterKey ? pageState.page : 1;
  const page = Math.min(Math.max(1, rawPage), totalPages);
  const pagedRepositories = isTreeView
    ? filteredRepositories
    : filteredRepositories.slice((page - 1) * PAGE_SIZE, page * PAGE_SIZE);

  const hasActiveFilters = Boolean(
    keyword.trim() || selectedLanguage || statusFilter !== "all" || sortBy !== "default"
  );

  const updatePage = (nextPage: number) => {
    setPageState({
      filterKey,
      page: Math.min(Math.max(1, nextPage), totalPages),
    });
  };

  const handleResetFilters = () => {
    setSelectedLanguage(null);
    setStatusFilter("all");
    setSortBy("default");
    onClearKeyword?.();
  };

  const pagination =
    !isTreeView && totalPages > 1 ? (
      <nav
        aria-label="Pagination"
        className="mt-8 flex items-center justify-center gap-3"
      >
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-9 rounded-lg border-border/70 px-3"
          onClick={() => updatePage(page - 1)}
          disabled={page === 1 || refreshing}
        >
          <ChevronLeft className="mr-1 h-4 w-4" />
          {t("home.bookmarks.previous")}
        </Button>
        <span className="rounded-lg border border-border/60 bg-muted/40 px-3 py-1.5 font-mono text-xs tabular-nums text-muted-foreground">
          {t("home.bookmarks.pageInfo", {
            current: page,
            total: totalPages,
          })}
        </span>
        <Button
          type="button"
          variant="outline"
          size="sm"
          className="h-9 rounded-lg border-border/70 px-3"
          onClick={() => updatePage(page + 1)}
          disabled={page === totalPages || refreshing}
        >
          {t("home.bookmarks.next")}
          <ChevronRight className="ml-1 h-4 w-4" />
        </Button>
      </nav>
    ) : null;

  if (loadError && repositories.length === 0) {
    return (
      <div className={cn("w-full", className)}>
        <div className="mb-4 flex items-center justify-between">
          <h2 className="text-lg font-semibold tracking-tight">
            {t("home.publicRepository.title")}
          </h2>
        </div>
        <div className="flex flex-col items-center justify-center rounded-2xl border border-dashed border-border/80 bg-muted/20 px-6 py-14 text-center">
          <span className="mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-destructive/10 text-destructive">
            <XCircle className="h-6 w-6" />
          </span>
          <p className="mb-4 max-w-md text-sm text-muted-foreground">
            {t("home.publicRepository.loadError")}
          </p>
          <Button
            type="button"
            variant="outline"
            className="rounded-lg"
            onClick={onRefresh}
            disabled={refreshing}
          >
            <RefreshCw className={cn("mr-2 h-4 w-4", refreshing && "animate-spin")} />
            {t("home.repository.retry")}
          </Button>
        </div>
      </div>
    );
  }

  return (
    <div className={cn("w-full", className)}>
      {/* Catalog Workbench Header & Controls */}
      <div className="mb-4 flex flex-col gap-3 lg:flex-row lg:items-center lg:justify-between">
        <div className="flex min-w-0 items-center gap-2.5">
          <h2 className="text-lg font-semibold tracking-tight text-foreground">
            {t("home.publicRepository.title")}
          </h2>
          <span className="inline-flex items-center rounded-full border border-border/70 bg-muted/50 px-2.5 py-0.5 font-mono text-xs tabular-nums text-muted-foreground">
            {t("home.repository.tree.count", { count: total })}
          </span>
        </div>

        <div className="flex flex-wrap items-center gap-2">
          {/* Status filter pills */}
          <div
            className="inline-flex items-center rounded-lg border border-border/70 bg-muted/30 p-0.5"
            role="group"
            aria-label={t("home.publicRepository.title")}
          >
            {(
              [
                { id: "all", label: t("home.filters.statusAll"), count: statusCounts.all },
                { id: "ready", label: t("home.filters.statusReady"), count: statusCounts.ready },
                ...(statusCounts.active > 0
                  ? [
                      {
                        id: "active" as const,
                        label: t("home.filters.statusActive"),
                        count: statusCounts.active,
                      },
                    ]
                  : []),
              ] as Array<{ id: StatusFilter; label: string; count: number }>
            ).map((option) => {
              const isSelected = statusFilter === option.id;
              return (
                <button
                  key={option.id}
                  type="button"
                  aria-pressed={isSelected}
                  onClick={() => setStatusFilter(option.id)}
                  className={cn(
                    "inline-flex h-7 cursor-pointer items-center gap-1.5 rounded-md px-2.5 text-xs font-medium transition-colors",
                    "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-teal-500/40",
                    isSelected
                      ? "bg-background text-foreground shadow-xs"
                      : "text-muted-foreground hover:text-foreground"
                  )}
                >
                  <span>{option.label}</span>
                  <span className="font-mono text-[10px] tabular-nums opacity-70">
                    {option.count}
                  </span>
                </button>
              );
            })}
          </div>

          {/* Sort dropdown */}
          <Select
            value={sortBy}
            onValueChange={(value) => setSortBy(value as SortOption)}
          >
            <SelectTrigger
              aria-label={t("home.filters.sortLabel")}
              className="h-8 w-[148px] rounded-lg border-border/70 bg-background/80 text-xs shadow-none"
            >
              <ArrowUpDown className="mr-1.5 h-3.5 w-3.5 text-muted-foreground" />
              <SelectValue />
            </SelectTrigger>
            <SelectContent align="end">
              <SelectItem value="default">{t("home.filters.sortDefault")}</SelectItem>
              <SelectItem value="stars">{t("home.filters.sortStars")}</SelectItem>
              <SelectItem value="newest">{t("home.filters.sortNewest")}</SelectItem>
              <SelectItem value="name">{t("home.filters.sortName")}</SelectItem>
            </SelectContent>
          </Select>

          {/* View mode switcher */}
          <div className="inline-flex items-center rounded-lg border border-border/70 bg-muted/30 p-0.5">
            <Button
              type="button"
              variant={viewMode === "grid" ? "secondary" : "ghost"}
              size="sm"
              aria-pressed={viewMode === "grid"}
              className={cn(
                "h-7 gap-1.5 rounded-md px-2.5 text-xs",
                viewMode === "grid" && "bg-background shadow-xs hover:bg-background"
              )}
              onClick={() => setViewMode("grid")}
            >
              <LayoutGrid className="h-3.5 w-3.5" />
              {t("home.repository.view.grid")}
            </Button>
            <Button
              type="button"
              variant={viewMode === "tree" ? "secondary" : "ghost"}
              size="sm"
              aria-pressed={viewMode === "tree"}
              className={cn(
                "h-7 gap-1.5 rounded-md px-2.5 text-xs",
                viewMode === "tree" && "bg-background shadow-xs hover:bg-background"
              )}
              onClick={() => setViewMode("tree")}
            >
              <ListTree className="h-3.5 w-3.5" />
              {t("home.repository.view.tree")}
            </Button>
          </div>

          {/* Refresh button */}
          <Button
            type="button"
            variant="outline"
            size="icon"
            className="h-8 w-8 shrink-0 rounded-lg border-border/70 bg-background/80"
            onClick={onRefresh}
            disabled={refreshing}
            aria-label={t("home.hero.refresh")}
            title={t("home.hero.refresh")}
          >
            <RefreshCw className={cn("h-3.5 w-3.5", refreshing && "animate-spin")} />
          </Button>
        </div>
      </div>

      {/* Language filter rail */}
      {languages.length > 0 && (
        <div className="mb-6 rounded-xl border border-border/60 bg-muted/20 px-3 py-2.5">
          <LanguageTags
            languages={languages}
            selectedLanguage={selectedLanguage}
            onLanguageChange={setSelectedLanguage}
          />
        </div>
      )}

      {/* Results body */}
      {refreshing && repositories.length === 0 ? (
        <RepositoryGridSkeleton />
      ) : repositories.length === 0 && !keyword && !selectedLanguage ? (
        <div className="flex flex-col items-center justify-center rounded-2xl border border-dashed border-border/80 bg-muted/20 px-6 py-16 text-center">
          <span className="mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-muted text-muted-foreground">
            <GitBranch className="h-6 w-6" />
          </span>
          <p className="text-sm font-medium text-foreground">
            {t("home.publicRepository.empty")}
          </p>
        </div>
      ) : pagedRepositories.length === 0 ? (
        <div className="flex flex-col items-center justify-center rounded-2xl border border-dashed border-border/80 bg-muted/20 px-6 py-14 text-center">
          <span className="mb-4 flex h-12 w-12 items-center justify-center rounded-2xl bg-muted text-muted-foreground">
            <Search className="h-6 w-6" />
          </span>
          <p className="text-sm font-medium text-foreground">
            {t("home.publicRepository.noResults")}
          </p>
          <p className="mt-1 text-xs text-muted-foreground">
            {t("ui.tryAnotherSearch")}
          </p>
          <div className="mt-5 flex flex-wrap items-center justify-center gap-2">
            {parsedTarget && (
              <Button
                asChild
                size="sm"
                className="h-9 gap-1.5 rounded-lg bg-teal-600 text-white hover:bg-teal-500"
              >
                <Link href={parsedTarget.path}>
                  <span>
                    {t("home.filters.openWiki")}: {parsedTarget.displayLabel}
                  </span>
                  <ArrowRight className="h-3.5 w-3.5" />
                </Link>
              </Button>
            )}
            {hasActiveFilters && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                className="h-9 gap-1.5 rounded-lg"
                onClick={handleResetFilters}
              >
                <RotateCcw className="h-3.5 w-3.5" />
                {t("home.filters.resetFilters")}
              </Button>
            )}
          </div>
        </div>
      ) : (
        <>
          {viewMode === "tree" ? (
            <RepositoryExplorerView
              repositories={pagedRepositories}
              emptyMessage={t("home.publicRepository.empty")}
              labels={{
                treeTitle: t("home.repository.tree.title"),
                allRepositories: t("home.repository.tree.all"),
                repositoryCount: (count) =>
                  t("home.repository.tree.count", { count }),
                emptyFolder: t("home.repository.tree.emptyFolder"),
                expandFolder: t("home.repository.tree.expandFolder"),
                collapseFolder: t("home.repository.tree.collapseFolder"),
                filterPlaceholder: t("home.repository.tree.filterPlaceholder"),
                noMatch: t("home.repository.tree.noMatch"),
              }}
              renderRepository={(repo) => (
                <PublicRepositoryCard repository={repo} variant="tree" />
              )}
            />
          ) : (
            <div className="grid grid-cols-1 gap-4 md:grid-cols-2 xl:grid-cols-3">
              {pagedRepositories.map((repo) => (
                <PublicRepositoryCard key={repo.id} repository={repo} />
              ))}
            </div>
          )}
          {pagination}
        </>
      )}
    </div>
  );
}
