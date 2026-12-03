"use client";

import { useState, useEffect, useCallback } from "react";
import Link from "next/link";
import { Button } from "@/components/ui/button";
import { useTranslations } from "@/hooks/use-translations";
import { useAuth } from "@/contexts/auth-context";
import type {
  RepositoryItemResponse,
  RepositoryStatus,
} from "@/types/repository";
import { getRepositorySourceTypeLabelKey } from "@/lib/repository-source";
import {
  formatRepositoryLocation,
  getLanguageDotColor,
  getOrgBadgeTone,
  getOrgInitials,
} from "@/lib/home-search";
import {
  ArrowUpRight,
  Bell,
  Bookmark,
  Calendar,
  GitBranch,
  GitFork,
  Loader2,
  Star,
} from "lucide-react";
import { cn } from "@/lib/utils";
import { buildRepoBasePath } from "@/lib/repo-route";
import { addBookmark, removeBookmark, getBookmarkStatus } from "@/lib/bookmark-api";
import { addSubscription, removeSubscription, getSubscriptionStatus } from "@/lib/subscription-api";
import { toast } from "sonner";

const STATUS_STYLE: Record<
  RepositoryStatus,
  {
    dotClassName: string;
    pillClassName: string;
    labelKey: string;
  }
> = {
  Pending: {
    dotClassName: "bg-amber-500",
    pillClassName:
      "border-amber-500/25 bg-amber-500/10 text-amber-700 dark:text-amber-300",
    labelKey: "pending",
  },
  Processing: {
    dotClassName: "bg-sky-500",
    pillClassName:
      "border-sky-500/25 bg-sky-500/10 text-sky-700 dark:text-sky-300",
    labelKey: "processing",
  },
  Completed: {
    dotClassName: "bg-emerald-500",
    pillClassName:
      "border-emerald-500/25 bg-emerald-500/10 text-emerald-700 dark:text-emerald-300",
    labelKey: "completed",
  },
  Failed: {
    dotClassName: "bg-rose-500",
    pillClassName:
      "border-rose-500/25 bg-rose-500/10 text-rose-700 dark:text-rose-300",
    labelKey: "failed",
  },
};

function StatusPill({ status }: { status: RepositoryStatus }) {
  const t = useTranslations();
  const config = STATUS_STYLE[status] ?? STATUS_STYLE.Pending;

  return (
    <span
      className={cn(
        "inline-flex shrink-0 items-center gap-1.5 whitespace-nowrap rounded-full border px-2 py-0.5 text-[11px] font-medium",
        config.pillClassName
      )}
    >
      {status === "Processing" ? (
        <Loader2 className="h-3 w-3 shrink-0 animate-spin" aria-hidden="true" />
      ) : (
        <span
          className={cn("h-1.5 w-1.5 shrink-0 rounded-full", config.dotClassName)}
          aria-hidden="true"
        />
      )}
      {t(`home.repository.status.${config.labelKey}`)}
    </span>
  );
}

interface PublicRepositoryCardProps {
  repository: RepositoryItemResponse;
  variant?: "default" | "tree";
  featured?: boolean;
}

function getRepositoryLeafName(repository: RepositoryItemResponse) {
  const repoSegments = repository.repoName.split("/").filter(Boolean);
  return repoSegments.at(-1) || repository.repoName || repository.orgName;
}

export function PublicRepositoryCard({
  repository,
  variant = "default",
  featured = false,
}: PublicRepositoryCardProps) {
  const t = useTranslations();
  const { user } = useAuth();
  const createdDate = new Date(repository.createdAt).toLocaleDateString();
  const wikiUrl = buildRepoBasePath(repository.orgName, repository.repoName);
  const isTreeVariant = variant === "tree";
  const leafName = getRepositoryLeafName(repository);
  const formattedLocation = formatRepositoryLocation(
    repository.sourceLocation || repository.gitUrl
  );

  const [isBookmarked, setIsBookmarked] = useState(false);
  const [isSubscribed, setIsSubscribed] = useState(false);
  const [bookmarkLoading, setBookmarkLoading] = useState(false);
  const [subscribeLoading, setSubscribeLoading] = useState(false);

  // 获取收藏和订阅状态
  useEffect(() => {
    if (!user) return;
    let active = true;

    const fetchStatus = async () => {
      try {
        const [bookmarkRes, subscribeRes] = await Promise.all([
          getBookmarkStatus(repository.id, user.id),
          getSubscriptionStatus(repository.id, user.id),
        ]);
        if (!active) return;
        setIsBookmarked(bookmarkRes.isBookmarked);
        setIsSubscribed(subscribeRes.isSubscribed);
      } catch {
        // 静默处理错误
      }
    };

    fetchStatus();

    return () => {
      active = false;
    };
  }, [user, repository.id]);

  const handleBookmark = useCallback(
    async (e: React.MouseEvent) => {
      e.preventDefault();
      e.stopPropagation();
      if (!user || bookmarkLoading) return;

      setBookmarkLoading(true);
      try {
        if (isBookmarked) {
          await removeBookmark(repository.id, user.id);
          setIsBookmarked(false);
          toast.success(t("home.actions.bookmarkRemoved"));
        } else {
          await addBookmark({ userId: user.id, repositoryId: repository.id });
          setIsBookmarked(true);
          toast.success(t("home.actions.bookmarkSuccess"));
        }
      } catch {
        toast.error(t("home.actions.actionError"));
      } finally {
        setBookmarkLoading(false);
      }
    },
    [user, repository.id, isBookmarked, bookmarkLoading, t]
  );

  const handleSubscribe = useCallback(
    async (e: React.MouseEvent) => {
      e.preventDefault();
      e.stopPropagation();
      if (!user || subscribeLoading) return;

      setSubscribeLoading(true);
      try {
        if (isSubscribed) {
          await removeSubscription(repository.id, user.id);
          setIsSubscribed(false);
          toast.success(t("home.actions.subscribeRemoved"));
        } else {
          await addSubscription({ userId: user.id, repositoryId: repository.id });
          setIsSubscribed(true);
          toast.success(t("home.actions.subscribeSuccess"));
        }
      } catch {
        toast.error(t("home.actions.actionError"));
      } finally {
        setSubscribeLoading(false);
      }
    },
    [user, repository.id, isSubscribed, subscribeLoading, t]
  );

  const bookmarkLabel = isBookmarked
    ? t("home.actions.bookmarked")
    : t("home.actions.bookmark");
  const subscribeLabel = isSubscribed
    ? t("home.actions.subscribed")
    : t("home.actions.subscribe");

  return (
    <article
      className={cn(
        "group relative flex h-full flex-col overflow-hidden rounded-xl border bg-card/75 p-4 transition-all duration-200",
        "hover:-translate-y-0.5 hover:border-teal-500/40 hover:bg-card hover:shadow-[0_14px_32px_-20px_rgba(0,0,0,0.45)]",
        "focus-within:border-teal-500/50 focus-within:ring-2 focus-within:ring-teal-500/20",
        featured
          ? "border-teal-500/25 bg-gradient-to-b from-teal-500/[0.04] via-card/90 to-card"
          : "border-border/70"
      )}
    >
      {/* Subtle top accent bar on hover */}
      <div
        aria-hidden="true"
        className="pointer-events-none absolute inset-x-0 top-0 h-[2px] bg-gradient-to-r from-transparent via-teal-500/60 to-transparent opacity-0 transition-opacity duration-200 group-hover:opacity-100"
      />

      {/* Header: Avatar/Icon + Org/Repo + Status */}
      <div className="flex items-start justify-between gap-3">
        <div className="flex min-w-0 flex-1 items-start gap-2.5">
          {isTreeVariant ? (
            <span
              aria-hidden="true"
              className="mt-0.5 flex h-8 w-8 shrink-0 items-center justify-center rounded-lg border border-border/60 bg-muted/50 text-muted-foreground transition-colors group-hover:border-teal-500/30 group-hover:text-teal-600 dark:group-hover:text-teal-400"
            >
              <GitBranch className="h-4 w-4" />
            </span>
          ) : (
            <span
              aria-hidden="true"
              className={cn(
                "mt-0.5 flex h-9 w-9 shrink-0 items-center justify-center rounded-lg text-[11px] font-semibold tracking-wide ring-1",
                getOrgBadgeTone(repository.orgName)
              )}
            >
              {getOrgInitials(repository.orgName)}
            </span>
          )}

          <div className="min-w-0 flex-1">
            {!isTreeVariant && (
              <p className="truncate text-[11px] font-medium text-muted-foreground">
                {repository.orgName}
              </p>
            )}
            <h3 className="min-w-0 truncate text-[15px] font-semibold tracking-tight text-foreground transition-colors group-hover:text-teal-600 dark:group-hover:text-teal-400">
              <Link
                href={wikiUrl}
                className="after:absolute after:inset-0 focus-visible:outline-none"
              >
                {isTreeVariant ? leafName : repository.repoName}
              </Link>
            </h3>
          </div>
        </div>

        <StatusPill status={repository.statusName} />
      </div>

      {/* Source tag & formatted repository location */}
      <div className="mb-4 mt-3 flex min-w-0 items-center gap-2">
        <span className="inline-flex max-w-[7.5rem] shrink-0 items-center rounded-md border border-border/60 bg-muted/50 px-2 py-0.5 text-[11px] font-medium text-muted-foreground">
          <span className="truncate">
            {t(
              `home.repository.${getRepositorySourceTypeLabelKey(
                repository.sourceType,
                repository.sourceTypeName
              )}`
            )}
          </span>
        </span>
        {formattedLocation && (
          <p
            className="min-w-0 truncate font-mono text-[11px] text-muted-foreground/85"
            title={repository.sourceLocation || repository.gitUrl}
          >
            {formattedLocation}
          </p>
        )}
      </div>

      {/* Footer metadata & actions */}
      <div className="mt-auto flex min-w-0 items-center justify-between gap-2 border-t border-border/50 pt-3">
        <div className="flex min-w-0 flex-wrap items-center gap-x-3 gap-y-1 text-xs text-muted-foreground">
          {repository.primaryLanguage && (
            <span className="inline-flex min-w-0 items-center gap-1.5 font-medium text-foreground/80">
              <span
                aria-hidden="true"
                className={cn(
                  "h-2 w-2 shrink-0 rounded-full",
                  getLanguageDotColor(repository.primaryLanguage)
                )}
              />
              <span className="truncate">{repository.primaryLanguage}</span>
            </span>
          )}

          {typeof repository.starCount === "number" && (
            <span className="inline-flex items-center gap-1 tabular-nums">
              <Star className="h-3.5 w-3.5 shrink-0 text-amber-500/80" aria-hidden="true" />
              <span>{repository.starCount.toLocaleString()}</span>
            </span>
          )}

          {typeof repository.forkCount === "number" && (
            <span className="inline-flex items-center gap-1 tabular-nums">
              <GitFork className="h-3.5 w-3.5 shrink-0" aria-hidden="true" />
              <span>{repository.forkCount.toLocaleString()}</span>
            </span>
          )}

          <span className="inline-flex items-center gap-1 tabular-nums text-muted-foreground/80">
            <Calendar className="h-3 w-3 shrink-0" aria-hidden="true" />
            <span className="truncate">{createdDate}</span>
          </span>
        </div>

        <div className="relative z-10 flex shrink-0 items-center gap-0.5">
          {user ? (
            <>
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className={cn(
                  "h-7 w-7 rounded-md text-muted-foreground hover:bg-muted hover:text-foreground",
                  isBookmarked && "text-amber-500 hover:text-amber-600"
                )}
                onClick={handleBookmark}
                disabled={bookmarkLoading}
                aria-label={bookmarkLabel}
                aria-pressed={isBookmarked}
                title={bookmarkLabel}
              >
                {bookmarkLoading ? (
                  <Loader2 className="h-3.5 w-3.5 animate-spin" />
                ) : (
                  <Bookmark className={cn("h-3.5 w-3.5", isBookmarked && "fill-current")} />
                )}
              </Button>
              <Button
                type="button"
                variant="ghost"
                size="icon"
                className={cn(
                  "h-7 w-7 rounded-md text-muted-foreground hover:bg-muted hover:text-foreground",
                  isSubscribed && "text-teal-600 hover:text-teal-500 dark:text-teal-400"
                )}
                onClick={handleSubscribe}
                disabled={subscribeLoading}
                aria-label={subscribeLabel}
                aria-pressed={isSubscribed}
                title={subscribeLabel}
              >
                {subscribeLoading ? (
                  <Loader2 className="h-3.5 w-3.5 animate-spin" />
                ) : (
                  <Bell className={cn("h-3.5 w-3.5", isSubscribed && "fill-current")} />
                )}
              </Button>
            </>
          ) : (
            <span
              aria-hidden="true"
              className="inline-flex h-7 w-7 items-center justify-center rounded-md text-muted-foreground/60 transition-all duration-200 group-hover:translate-x-0.5 group-hover:-translate-y-0.5 group-hover:text-teal-600 dark:group-hover:text-teal-400"
            >
              <ArrowUpRight className="h-4 w-4" />
            </span>
          )}
        </div>
      </div>
    </article>
  );
}
