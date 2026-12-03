"use client";

import { useTranslations } from "@/hooks/use-translations";
import type { LanguageInfo } from "@/lib/recommendation-api";
import { getLanguageDotColor } from "@/lib/home-search";
import { cn } from "@/lib/utils";
import { Code2 } from "lucide-react";

interface LanguageTagsProps {
  languages: LanguageInfo[];
  selectedLanguage: string | null;
  onLanguageChange: (language: string | null) => void;
  className?: string;
}

export function LanguageTags({
  languages,
  selectedLanguage,
  onLanguageChange,
  className,
}: LanguageTagsProps) {
  const t = useTranslations();

  if (languages.length === 0) {
    return null;
  }

  return (
    <div
      className={cn(
        "flex items-center gap-1.5 overflow-x-auto pb-1 sm:flex-wrap sm:overflow-visible sm:pb-0",
        className
      )}
      role="group"
      aria-label={t("ui.selectLanguage")}
    >
      <span
        className="mr-0.5 hidden h-7 w-7 shrink-0 items-center justify-center rounded-lg border border-border/60 bg-muted/40 text-muted-foreground sm:inline-flex"
        aria-hidden="true"
      >
        <Code2 className="h-3.5 w-3.5" />
      </span>

      <button
        type="button"
        aria-pressed={selectedLanguage === null}
        onClick={() => onLanguageChange(null)}
        className={cn(
          "inline-flex h-7 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-3 text-xs font-medium transition-all duration-150",
          "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-teal-500/40",
          selectedLanguage === null
            ? "border-teal-500/40 bg-teal-500/12 text-teal-700 shadow-xs dark:text-teal-300"
            : "border-border/60 bg-background/70 text-muted-foreground hover:border-border hover:bg-muted/60 hover:text-foreground"
        )}
      >
        <span>{t("ui.allLanguages")}</span>
      </button>

      {languages.map((lang) => {
        const isSelected = selectedLanguage === lang.name;
        return (
          <button
            key={lang.name}
            type="button"
            aria-pressed={isSelected}
            onClick={() => onLanguageChange(isSelected ? null : lang.name)}
            className={cn(
              "inline-flex h-7 shrink-0 cursor-pointer items-center gap-1.5 rounded-full border px-2.5 text-xs font-medium transition-all duration-150",
              "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-teal-500/40",
              isSelected
                ? "border-teal-500/45 bg-teal-500/12 text-foreground shadow-xs"
                : "border-border/60 bg-background/60 text-muted-foreground hover:border-border hover:bg-muted/60 hover:text-foreground"
            )}
          >
            <span
              className={cn(
                "h-2 w-2 shrink-0 rounded-full",
                getLanguageDotColor(lang.name)
              )}
              aria-hidden="true"
            />
            <span>{lang.name}</span>
            <span
              className={cn(
                "rounded-full px-1.5 py-0.5 font-mono text-[10px] leading-none tabular-nums",
                isSelected
                  ? "bg-teal-500/15 text-teal-700 dark:text-teal-300"
                  : "bg-muted/80 text-muted-foreground/80"
              )}
            >
              {lang.count}
            </span>
          </button>
        );
      })}
    </div>
  );
}
