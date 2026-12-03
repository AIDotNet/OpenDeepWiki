"use client";

import { useCallback, useEffect, useMemo, useRef, useState, useTransition } from "react";
import Link from "next/link";
import { useRouter } from "next/navigation";
import { AppLayout } from "@/components/app-layout";
import { Input } from "@/components/ui/input";
import { Button } from "@/components/ui/button";
import {
  ArrowRight,
  Building2,
  CheckCircle2,
  Code2,
  Flame,
  FolderGit2,
  Plus,
  Puzzle,
  Search,
  Sparkles,
  X,
} from "lucide-react";
import { IntegrationsDialog } from "@/components/integrations-dialog";
import { useTranslations } from "@/hooks/use-translations";
import { RepositorySubmitForm } from "@/components/repo/repository-submit-form";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { useAuth } from "@/contexts/auth-context";
import { useScrollPosition } from "@/hooks/use-scroll-position";
import { PublicRepositoryList } from "@/components/repo/public-repository-list";
import { PublicRepositoryCard } from "@/components/repo/public-repository-card";
import {
  parseRepoSearchTarget,
  selectFeaturedRepositories,
} from "@/lib/home-search";
import { cn } from "@/lib/utils";
import type { LanguageInfo } from "@/lib/recommendation-api";
import type { RepositoryItemResponse } from "@/types/repository";
import { refreshHomePageCache } from "./home-actions";

interface HomePageClientProps {
  data: {
    repositories: RepositoryItemResponse[];
    languages: LanguageInfo[];
    error: boolean;
  };
}

export function HomePageClient({ data }: HomePageClientProps) {
  const t = useTranslations();
  const router = useRouter();
  const { user } = useAuth();
  const [activeItem, setActiveItem] = useState(t("sidebar.explore"));
  const [isFormOpen, setIsFormOpen] = useState(false);
  const [isIntegrationsOpen, setIsIntegrationsOpen] = useState(false);
  const [keyword, setKeyword] = useState("");
  const [isRefreshing, startRefresh] = useTransition();
  const searchInputRef = useRef<HTMLInputElement>(null);
  const { isScrolled } = useScrollPosition(160);

  const parsedTarget = useMemo(() => parseRepoSearchTarget(keyword), [keyword]);

  const catalogMetrics = useMemo(() => {
    const readyCount = data.repositories.filter(
      (repo) => repo.statusName === "Completed"
    ).length;
    const uniqueOrgs = new Set(
      data.repositories.map((repo) => repo.orgName.toLowerCase()).filter(Boolean)
    ).size;

    return {
      total: data.repositories.length,
      ready: readyCount,
      languages: data.languages.length,
      orgs: uniqueOrgs,
    };
  }, [data.repositories, data.languages]);

  const featuredRepositories = useMemo(
    () =>
      data.repositories.length >= 3
        ? selectFeaturedRepositories(data.repositories, 3)
        : [],
    [data.repositories]
  );

  // Press `/` anywhere outside editable fields to focus the command search bar
  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (
        event.key !== "/" ||
        event.metaKey ||
        event.ctrlKey ||
        event.altKey
      ) {
        return;
      }

      const target = event.target as HTMLElement | null;
      if (
        target &&
        (target.tagName === "INPUT" ||
          target.tagName === "TEXTAREA" ||
          target.tagName === "SELECT" ||
          target.isContentEditable)
      ) {
        return;
      }

      event.preventDefault();
      searchInputRef.current?.focus();
    };

    window.addEventListener("keydown", handleKeyDown);
    return () => window.removeEventListener("keydown", handleKeyDown);
  }, []);

  const refreshHomeData = useCallback(() => {
    startRefresh(() => {
      void refreshHomePageCache().then(() => {
        router.refresh();
      });
    });
  }, [router]);

  const handleSubmitSuccess = useCallback(() => {
    setIsFormOpen(false);
    refreshHomeData();
  }, [refreshHomeData]);

  const handleAddRepoClick = useCallback(() => {
    if (!user) {
      router.push("/auth");
      return;
    }
    setIsFormOpen(true);
  }, [user, router]);

  const handleExploreTrendingClick = useCallback(() => {
    router.push("/recommend?strategy=popular&window=7");
  }, [router]);

  const handleSearchSubmit = useCallback(
    (event: React.FormEvent<HTMLFormElement>) => {
      event.preventDefault();
      if (parsedTarget) {
        router.push(parsedTarget.path);
      }
    },
    [parsedTarget, router]
  );

  const showSpotlight =
    !data.error && !keyword.trim() && featuredRepositories.length > 0;

  return (
    <AppLayout
      activeItem={activeItem}
      onItemClick={setActiveItem}
      searchBox={{
        value: keyword,
        onChange: setKeyword,
        visible: isScrolled,
      }}
    >
      <div className="flex min-h-0 flex-1 flex-col">
        {/* Hero Command Surface */}
        <section className="relative overflow-hidden border-b border-border/70 bg-background">
          {/* Atmospheric teal wash */}
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-0 bg-[radial-gradient(ellipse_75%_65%_at_50%_-12%,rgba(20,184,166,0.14),transparent_68%)] dark:bg-[radial-gradient(ellipse_75%_65%_at_50%_-12%,rgba(20,184,166,0.18),transparent_68%)]"
          />
          {/* Technical dot-grid texture */}
          <div
            aria-hidden="true"
            className="pointer-events-none absolute inset-0 bg-[radial-gradient(circle,color-mix(in_oklab,var(--foreground)_11%,transparent)_1px,transparent_1px)] [background-size:22px_22px] [mask-image:radial-gradient(ellipse_80%_75%_at_50%_20%,#000_45%,transparent_100%)] opacity-60"
          />

          <div className="relative mx-auto flex w-full max-w-[1400px] flex-col gap-6 px-4 py-8 sm:px-6 sm:py-10 lg:px-8">
            {/* Top row: Editorial headline + Live catalog telemetry */}
            <div className="flex flex-col gap-6 lg:flex-row lg:items-end lg:justify-between">
              <div className="min-w-0 max-w-2xl space-y-3">
                <div className="inline-flex items-center gap-2 rounded-full border border-teal-500/25 bg-teal-500/8 px-3 py-1 text-xs font-medium text-teal-700 dark:text-teal-300">
                  <span
                    className="h-1.5 w-1.5 rounded-full bg-teal-500"
                    aria-hidden="true"
                  />
                  <span>{t("home.hero.eyebrow")}</span>
                </div>

                <h1 className="text-3xl font-semibold tracking-tight text-foreground sm:text-4xl">
                  {t("home.title")}
                </h1>

                <p className="max-w-xl text-sm leading-relaxed text-muted-foreground sm:text-[15px]">
                  {t("home.subtitle")}
                </p>
              </div>

              {/* Live telemetry cards */}
              {!data.error && catalogMetrics.total > 0 && (
                <dl className="grid shrink-0 grid-cols-2 gap-2.5 sm:grid-cols-4">
                  <div className="rounded-xl border border-border/70 bg-card/75 px-3.5 py-2.5 backdrop-blur-sm">
                    <dt className="flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground">
                      <FolderGit2 className="h-3.5 w-3.5 text-teal-600 dark:text-teal-400" aria-hidden="true" />
                      <span className="truncate">{t("home.hero.statsRepos")}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-xl font-semibold tabular-nums tracking-tight text-foreground">
                      {catalogMetrics.total.toLocaleString()}
                    </dd>
                  </div>

                  <div className="rounded-xl border border-border/70 bg-card/75 px-3.5 py-2.5 backdrop-blur-sm">
                    <dt className="flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground">
                      <CheckCircle2 className="h-3.5 w-3.5 text-emerald-500" aria-hidden="true" />
                      <span className="truncate">{t("home.hero.statsReady")}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-xl font-semibold tabular-nums tracking-tight text-foreground">
                      {catalogMetrics.ready.toLocaleString()}
                    </dd>
                  </div>

                  <div className="rounded-xl border border-border/70 bg-card/75 px-3.5 py-2.5 backdrop-blur-sm">
                    <dt className="flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground">
                      <Code2 className="h-3.5 w-3.5 text-sky-500" aria-hidden="true" />
                      <span className="truncate">{t("home.hero.statsLanguages")}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-xl font-semibold tabular-nums tracking-tight text-foreground">
                      {catalogMetrics.languages.toLocaleString()}
                    </dd>
                  </div>

                  <div className="rounded-xl border border-border/70 bg-card/75 px-3.5 py-2.5 backdrop-blur-sm">
                    <dt className="flex items-center gap-1.5 text-[11px] font-medium text-muted-foreground">
                      <Building2 className="h-3.5 w-3.5 text-violet-500" aria-hidden="true" />
                      <span className="truncate">{t("home.hero.statsOrgs")}</span>
                    </dt>
                    <dd className="mt-1 font-mono text-xl font-semibold tabular-nums tracking-tight text-foreground">
                      {catalogMetrics.orgs.toLocaleString()}
                    </dd>
                  </div>
                </dl>
              )}
            </div>

            {/* Command Search Bar + Quick Actions */}
            <div className="flex flex-col gap-3">
              <div className="flex flex-col gap-3 lg:flex-row lg:items-center">
                <form
                  onSubmit={handleSearchSubmit}
                  className={cn(
                    "relative flex-1 transition-all duration-200 ease-out",
                    isScrolled
                      ? "pointer-events-none -translate-y-1 opacity-0"
                      : "translate-y-0 opacity-100"
                  )}
                >
                  <Search
                    className="pointer-events-none absolute top-1/2 left-4 h-4 w-4 -translate-y-1/2 text-muted-foreground"
                    aria-hidden="true"
                  />
                  <Input
                    ref={searchInputRef}
                    value={keyword}
                    onChange={(e) => setKeyword(e.target.value)}
                    onKeyDown={(e) => {
                      if (e.key === "Escape") {
                        if (keyword) {
                          setKeyword("");
                        } else {
                          e.currentTarget.blur();
                        }
                      }
                    }}
                    placeholder={t("home.searchPlaceholder")}
                    maxLength={120}
                    className="h-12 rounded-xl border-border/80 bg-card/90 pr-24 pl-11 text-sm shadow-[0_8px_24px_-16px_rgba(0,0,0,0.3)] backdrop-blur-sm transition-[border-color,box-shadow] focus-visible:border-teal-500/50 focus-visible:ring-2 focus-visible:ring-teal-500/20"
                  />
                  <div className="absolute top-1/2 right-2.5 flex -translate-y-1/2 items-center gap-1.5">
                    {keyword ? (
                      <button
                        type="button"
                        onClick={() => {
                          setKeyword("");
                          searchInputRef.current?.focus();
                        }}
                        aria-label={t("home.hero.clearSearch")}
                        className="inline-flex h-7 w-7 cursor-pointer items-center justify-center rounded-md text-muted-foreground transition-colors hover:bg-muted hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-teal-500/40"
                      >
                        <X className="h-3.5 w-3.5" />
                      </button>
                    ) : (
                      <kbd
                        className="hidden items-center rounded-md border border-border/80 bg-muted/70 px-1.5 py-0.5 font-mono text-[11px] text-muted-foreground sm:inline-flex"
                        title={t("home.hero.searchShortcut")}
                      >
                        /
                      </kbd>
                    )}
                  </div>
                </form>

                {/* Primary & Secondary Action Pills */}
                <div className="flex flex-wrap items-center gap-2">
                  <Dialog open={isFormOpen} onOpenChange={setIsFormOpen}>
                    <Button
                      type="button"
                      className="h-12 gap-2 rounded-xl bg-teal-600 px-4 text-sm font-medium text-white shadow-xs transition-colors hover:bg-teal-500"
                      onClick={handleAddRepoClick}
                    >
                      <Plus className="h-4 w-4" />
                      <span>{t("home.addPrivateRepo")}</span>
                    </Button>
                    <DialogContent className="max-h-[85vh] overflow-y-auto sm:max-w-2xl">
                      <DialogHeader className="sr-only">
                        <DialogTitle>{t("home.repository.submitTitle")}</DialogTitle>
                        <DialogDescription>
                          {t("home.repository.submitDescription")}
                        </DialogDescription>
                      </DialogHeader>
                      {user && (
                        <RepositorySubmitForm onSuccess={handleSubmitSuccess} />
                      )}
                    </DialogContent>
                  </Dialog>

                  <Button
                    type="button"
                    variant="outline"
                    className="h-12 gap-2 rounded-xl border-border/80 bg-card/80 px-4 text-sm hover:bg-muted/70"
                    onClick={handleExploreTrendingClick}
                  >
                    <Flame className="h-4 w-4 text-orange-500" />
                    <span>{t("home.exploreTrending")}</span>
                  </Button>

                  <Button
                    type="button"
                    variant="outline"
                    className="h-12 gap-2 rounded-xl border-border/80 bg-card/60 px-3.5 text-sm text-muted-foreground hover:bg-muted/70 hover:text-foreground"
                    onClick={() => setIsIntegrationsOpen(true)}
                  >
                    <Puzzle className="h-4 w-4 text-teal-600 dark:text-teal-400" />
                    <span className="hidden sm:inline">
                      {t("home.mcpIntegrationShort")}
                    </span>
                    <span className="sm:hidden">MCP</span>
                  </Button>
                </div>
              </div>

              {/* Smart URL / owner/repo direct jump bar */}
              {parsedTarget && (
                <div className="flex flex-wrap items-center justify-between gap-3 rounded-xl border border-teal-500/30 bg-teal-500/8 px-3.5 py-2.5 text-sm">
                  <div className="flex min-w-0 items-center gap-2.5">
                    <span className="flex h-7 w-7 shrink-0 items-center justify-center rounded-lg bg-teal-500/15 text-teal-700 dark:text-teal-300">
                      <FolderGit2 className="h-4 w-4" />
                    </span>
                    <div className="min-w-0">
                      <p className="truncate font-mono text-xs font-semibold text-foreground">
                        {parsedTarget.displayLabel}
                      </p>
                      <p className="truncate text-xs text-muted-foreground">
                        {t("home.hero.quickJumpHint")}
                      </p>
                    </div>
                  </div>
                  <Button
                    asChild
                    size="sm"
                    className="h-8 gap-1.5 rounded-lg bg-teal-600 text-xs text-white hover:bg-teal-500"
                  >
                    <Link href={parsedTarget.path}>
                      <span>{t("home.hero.jumpToWiki")}</span>
                      <ArrowRight className="h-3.5 w-3.5" />
                    </Link>
                  </Button>
                </div>
              )}
            </div>
          </div>

          <IntegrationsDialog
            open={isIntegrationsOpen}
            onOpenChange={setIsIntegrationsOpen}
          />
        </section>

        {/* Main Content Container */}
        <div className="mx-auto flex w-full max-w-[1400px] flex-1 flex-col gap-8 px-4 py-6 sm:px-6 sm:py-8 lg:px-8">
          {/* Featured Spotlight Strip */}
          {showSpotlight && (
            <section aria-labelledby="featured-wikis-heading">
              <div className="mb-4 flex items-end justify-between gap-4">
                <div className="min-w-0">
                  <div className="flex items-center gap-2">
                    <Sparkles
                      className="h-4 w-4 text-teal-600 dark:text-teal-400"
                      aria-hidden="true"
                    />
                    <h2
                      id="featured-wikis-heading"
                      className="text-base font-semibold tracking-tight text-foreground"
                    >
                      {t("home.spotlight.title")}
                    </h2>
                  </div>
                  <p className="mt-0.5 text-xs text-muted-foreground">
                    {t("home.spotlight.subtitle")}
                  </p>
                </div>

                <Link
                  href="/recommend?strategy=popular&window=7"
                  className="inline-flex shrink-0 items-center gap-1 text-xs font-medium text-teal-600 transition-colors hover:text-teal-500 dark:text-teal-400"
                >
                  <span>{t("home.spotlight.viewAllTrending")}</span>
                  <ArrowRight className="h-3.5 w-3.5" />
                </Link>
              </div>

              <div className="grid grid-cols-1 gap-4 md:grid-cols-3">
                {featuredRepositories.map((repo) => (
                  <PublicRepositoryCard
                    key={`featured-${repo.id}`}
                    repository={repo}
                    featured
                  />
                ))}
              </div>
            </section>
          )}

          {/* Full Repository Explorer Workbench */}
          <section className="flex-1">
            <PublicRepositoryList
              keyword={keyword}
              repositories={data.repositories}
              languages={data.languages}
              loadError={data.error}
              refreshing={isRefreshing}
              onRefresh={refreshHomeData}
              onClearKeyword={() => setKeyword("")}
            />
          </section>
        </div>
      </div>
    </AppLayout>
  );
}
