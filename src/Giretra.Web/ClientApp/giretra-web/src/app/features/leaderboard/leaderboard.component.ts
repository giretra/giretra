import { Component, inject, signal, computed, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import {
  ApiService,
  LeaderboardPlayerEntry,
  LeaderboardAchieverEntry,
  LeaderboardBotEntry,
  LeaderboardViewerEntry,
  PlayerProfileResponse,
} from '../../core/services/api.service';
import { AuthService } from '../../core/services/auth.service';
import { TableModule } from 'primeng/table';
import { TagModule } from 'primeng/tag';
import { AvatarModule } from 'primeng/avatar';
import { ButtonModule } from 'primeng/button';
import { SelectButtonModule } from 'primeng/selectbutton';
import { SkeletonModule } from 'primeng/skeleton';
import { TranslocoDirective, TranslocoService } from '@jsverse/transloco';
import { PlayerProfilePopupComponent } from '../../shared/components/player-profile-popup/player-profile-popup.component';

type Board = 'players' | 'achievers' | 'bots';

/** A line of the players table: a player, or a marker for the players skipped between two shown ranks. */
type PlayerRow = { player: LeaderboardPlayerEntry; gap?: undefined } | { gap: number; player?: undefined };

interface Goal {
  key: string;
  params?: Record<string, string | number>;
}

/** Rows shown before the reader asks for the full ranking. */
const COMPACT_ROWS = 10;
const PODIUM_ROWS = 3;
const PAGE_SIZE = 20;

@Component({
  selector: 'app-leaderboard',
  standalone: true,
  imports: [
    FormsModule,
    TranslocoDirective,
    PlayerProfilePopupComponent,
    TableModule,
    TagModule,
    AvatarModule,
    ButtonModule,
    SelectButtonModule,
    SkeletonModule,
  ],
  template: `
    <div class="lb" *transloco="let t">
      @if (loading()) {
        <p-skeleton height="8.5rem" borderRadius="24px" />
        <p-skeleton height="26rem" borderRadius="24px" />
      } @else {
        <!-- Where the reader stands -->
        <section class="g-card standing">
          @if (me(); as m) {
            @if (m.rank !== null) {
              <div class="standing-main">
                <span class="standing-label">{{ t('leaderboard.yourRanking') }}</span>
                <div class="standing-rank">
                  <span class="standing-value">#{{ fmt(m.rank) }}</span>
                  <span class="standing-of">
                    {{ t('leaderboard.rankOf', { total: fmt(playerCount()) }) }} · {{ t('leaderboard.topPercent', { percent: topPercent() }) }}
                  </span>
                </div>
                <span class="standing-sub">{{ m.rating }} {{ t('leaderboard.columns.rating') }} · {{ m.winRate }}% {{ t('leaderboard.columns.winRate') }}</span>
              </div>
              <div class="standing-goal">
                @if (goal(); as g) {
                  <span class="goal-text">{{ t(g.key, g.params) }}</span>
                }
                <p-button [label]="t('leaderboard.playRated')" icon="pi pi-play" (onClick)="playRated()" />
              </div>
            } @else {
              <div class="standing-main">
                <span class="standing-label">{{ t('leaderboard.yourRanking') }}</span>
                <span class="standing-value small">{{ t('leaderboard.unrankedTitle') }}</span>
                <div class="progress" role="progressbar" [attr.aria-valuenow]="m.gamesPlayed" aria-valuemin="0" [attr.aria-valuemax]="m.gamesRequired">
                  <span [style.width.%]="progressPercent()"></span>
                </div>
                <span class="standing-sub">{{ t('leaderboard.gamesProgress', { played: m.gamesPlayed, needed: m.gamesRequired }) }}</span>
              </div>
              <div class="standing-goal">
                <span class="goal-text">{{ t('leaderboard.unrankedGoal', { count: m.gamesRequired - m.gamesPlayed }) }}</span>
                <p-button [label]="t('leaderboard.playRated')" icon="pi pi-play" (onClick)="playRated()" />
              </div>
            }
          } @else {
            <div class="standing-main">
              <span class="standing-label">{{ t('leaderboard.rankedPlayers') }}</span>
              <span class="standing-value">{{ fmt(playerCount()) }}</span>
            </div>
          }
        </section>

        <!-- One board at a time -->
        <section class="g-card board">
          <div class="board-head">
            <p-selectbutton
              [options]="boardChoices()"
              optionLabel="label"
              optionValue="value"
              [ngModel]="board()"
              (ngModelChange)="board.set($event)"
              [allowEmpty]="false"
              size="small"
              [attr.aria-label]="t('leaderboard.title')"
            />
          </div>

          @switch (board()) {
            @case ('players') {
              @if (players().length === 0) {
                <div class="g-empty compact"><span class="g-empty-hint">{{ t('leaderboard.noPlayers') }}</span></div>
              } @else {
                <p-table [value]="rows()" size="small" styleClass="lb-table" [tableStyle]="{ 'table-layout': 'fixed', width: '100%' }">
                  <ng-template #header>
                    <tr>
                      <th class="col-rank">{{ t('leaderboard.columns.rank') }}</th>
                      <th>{{ t('leaderboard.columns.player') }}</th>
                      <th class="num">{{ t('leaderboard.columns.rating') }}</th>
                      <th class="num hide-xs">{{ t('leaderboard.columns.winRate') }}</th>
                    </tr>
                  </ng-template>
                  <ng-template #body let-r>
                    @if (r.gap) {
                      <tr class="gap-row">
                        <!-- No single cell across all four columns: the last one is hidden on phones -->
                        <td class="col-rank"><i class="pi pi-ellipsis-v"></i></td>
                        <td colspan="2">{{ t('leaderboard.gap', { count: fmt(r.gap) }) }}</td>
                        <td class="hide-xs"></td>
                      </tr>
                    } @else {
                      <tr class="clickable" [class.me]="isMe(r.player.playerId)" (click)="openProfile(r.player.playerId)">
                        <td class="col-rank"><span class="rank" [class]="rankClass(r.player.rank)">{{ r.player.rank }}</span></td>
                        <td>
                          <div class="who">
                            @if (r.player.avatarUrl) {
                              <p-avatar [image]="r.player.avatarUrl" shape="circle" />
                            } @else {
                              <p-avatar [label]="nameOf(r.player).charAt(0).toUpperCase()" shape="circle" />
                            }
                            <span class="who-name">{{ nameOf(r.player) }}</span>
                            @if (isMe(r.player.playerId)) {
                              <p-tag [value]="t('leaderboard.you')" [rounded]="true" styleClass="you-tag" />
                            }
                          </div>
                        </td>
                        <td class="num strong">{{ r.player.rating }}</td>
                        <td class="num hide-xs">{{ r.player.winRate }}%</td>
                      </tr>
                    }
                  </ng-template>
                </p-table>
                <div class="board-foot">
                  <span>{{ t('leaderboard.showing', { shown: fmt(shownCount()), total: fmt(playerCount()) }) }}</span>
                  <div class="board-actions">
                    @if (!expanded()) {
                      @if (shownCount() < playerCount()) {
                        <p-button [label]="t('leaderboard.showAll')" [text]="true" size="small" (onClick)="expanded.set(true)" />
                      }
                    } @else {
                      @if (canFocusOnMe()) {
                        <p-button [label]="t('leaderboard.showMine')" [text]="true" size="small" (onClick)="expanded.set(false)" />
                      }
                      @if (players().length < playerCount()) {
                        <p-button
                          [label]="t('leaderboard.showMore', { count: nextPageSize() })"
                          [outlined]="true"
                          size="small"
                          [loading]="loadingMore()"
                          (onClick)="loadMore()"
                        />
                      }
                    }
                  </div>
                </div>
              }
            }

            @case ('achievers') {
              @if (achievers().length === 0) {
                <div class="g-empty compact"><span class="g-empty-hint">{{ t('leaderboard.noAchievers') }}</span></div>
              } @else {
                <p-table [value]="achievers()" size="small" styleClass="lb-table" [tableStyle]="{ 'table-layout': 'fixed', width: '100%' }">
                  <ng-template #header>
                    <tr>
                      <th class="col-rank">{{ t('leaderboard.columns.rank') }}</th>
                      <th>{{ t('leaderboard.columns.player') }}</th>
                      <th class="num">{{ t('leaderboard.columns.points') }}</th>
                      <th class="num hide-xs">{{ t('leaderboard.columns.count') }}</th>
                    </tr>
                  </ng-template>
                  <ng-template #body let-a>
                    <tr class="clickable" [class.me]="isMe(a.playerId)" (click)="openProfile(a.playerId)">
                      <td class="col-rank"><span class="rank" [class]="rankClass(a.rank)">{{ a.rank }}</span></td>
                      <td>
                        <div class="who">
                          @if (a.avatarUrl) {
                            <p-avatar [image]="a.avatarUrl" shape="circle" />
                          } @else {
                            <p-avatar [label]="nameOf(a).charAt(0).toUpperCase()" shape="circle" />
                          }
                          <span class="who-name">{{ nameOf(a) }}</span>
                          @if (isMe(a.playerId)) {
                            <p-tag [value]="t('leaderboard.you')" [rounded]="true" styleClass="you-tag" />
                          }
                        </div>
                      </td>
                      <td class="num strong gold">{{ a.achievementPoints }}</td>
                      <td class="num hide-xs">{{ a.achievementCount }}</td>
                    </tr>
                  </ng-template>
                </p-table>
              }
            }

            @case ('bots') {
              @if (bots().length === 0) {
                <div class="g-empty compact"><span class="g-empty-hint">{{ t('leaderboard.noBots') }}</span></div>
              } @else {
                <p-table [value]="bots()" size="small" styleClass="lb-table" [tableStyle]="{ 'table-layout': 'fixed', width: '100%' }">
                  <ng-template #header>
                    <tr>
                      <th class="col-rank">{{ t('leaderboard.columns.rank') }}</th>
                      <th>{{ t('leaderboard.columns.bot') }}</th>
                      <th class="num">{{ t('leaderboard.columns.rating') }}</th>
                      <th class="hide-xs author">{{ t('leaderboard.columns.author') }}</th>
                    </tr>
                  </ng-template>
                  <ng-template #body let-b>
                    <tr class="clickable" (click)="openProfile(b.playerId)">
                      <td class="col-rank"><span class="rank" [class]="rankClass(b.rank)">{{ b.rank }}</span></td>
                      <td>
                        <div class="who">
                          <p-avatar icon="pi pi-microchip" shape="circle" styleClass="bot-avatar" />
                          <span class="who-name">{{ b.displayName }}</span>
                        </div>
                      </td>
                      <td class="num strong">{{ b.rating }}</td>
                      <td class="hide-xs muted-cell">{{ b.author || t('leaderboard.builtIn') }}</td>
                    </tr>
                  </ng-template>
                </p-table>
              }
            }
          }
        </section>
      }
    </div>

    @if (profileData()) {
      <app-player-profile-popup
        [profile]="profileData()!"
        (closed)="closeProfile()"
      />
    }
  `,
  styles: [`
    .lb { display:flex; flex-direction:column; gap:1.5rem; max-width:56rem; margin:0 auto; }

    .standing { display:flex; align-items:center; justify-content:space-between; gap:1rem 2rem; flex-wrap:wrap; background:linear-gradient(135deg, color-mix(in srgb, var(--p-yellow-400) 16%, var(--surface-card)), var(--surface-card)); border-color:color-mix(in srgb, var(--p-yellow-400) 35%, transparent); }
    .standing-main { display:flex; flex-direction:column; gap:0.25rem; min-width:0; }
    .standing-label { font-size:0.8125rem; font-weight:600; color:var(--text-color-secondary); }
    .standing-rank { display:flex; align-items:baseline; gap:0.625rem; flex-wrap:wrap; }
    .standing-value { font-size:2.25rem; font-weight:700; line-height:1.1; font-variant-numeric:tabular-nums; color:var(--p-yellow-400); }
    .standing-value.small { font-size:1.5rem; }
    .standing-of { font-size:0.9375rem; font-weight:600; font-variant-numeric:tabular-nums; }
    .standing-sub { font-size:0.8125rem; color:var(--text-color-secondary); }
    .standing-goal { display:flex; align-items:center; gap:0.75rem 1rem; flex-wrap:wrap; }
    .goal-text { font-weight:600; max-width:22rem; }
    .progress { width:min(14rem, 100%); height:0.5rem; border-radius:999px; overflow:hidden; background:color-mix(in srgb, var(--p-yellow-400) 20%, transparent); margin:0.25rem 0; }
    .progress span { display:block; height:100%; background:var(--p-yellow-400); }

    .board { display:flex; flex-direction:column; padding-bottom:0.75rem; }
    .board-head { display:flex; padding-bottom:0.75rem; }
    .board-foot { display:flex; align-items:center; justify-content:space-between; gap:0.5rem 1rem; flex-wrap:wrap; padding:0.75rem 0.5rem 0; font-size:0.8125rem; color:var(--text-color-secondary); font-variant-numeric:tabular-nums; }
    .board-actions { display:flex; align-items:center; gap:0.5rem; flex-wrap:wrap; }
    .g-empty.compact { padding:1.5rem 0.5rem; }

    :host ::ng-deep .lb-table .p-datatable-thead > tr > th { background:transparent; font-size:0.6875rem; font-weight:600; text-transform:uppercase; letter-spacing:0.06em; color:var(--text-color-secondary); padding:0.5rem 0.5rem; }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr { background:transparent; }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr > td { padding:0.5rem 0.5rem; border-color:color-mix(in srgb, var(--surface-border) 60%, transparent); }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr.clickable { cursor:pointer; transition:background-color var(--transition-duration); }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr.clickable:hover { background:var(--surface-hover); }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr.me { background:color-mix(in srgb, var(--p-yellow-400) 12%, transparent); }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr.me:hover { background:color-mix(in srgb, var(--p-yellow-400) 18%, transparent); }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr.gap-row > td { font-size:0.75rem; color:var(--text-color-secondary); padding:0.375rem 0.5rem; border-style:dashed; font-variant-numeric:tabular-nums; }
    :host ::ng-deep .lb-table .p-datatable-tbody > tr:last-child > td { border-bottom:none; }
    :host ::ng-deep .lb-table .p-avatar { width:1.75rem; height:1.75rem; font-size:0.75rem; font-weight:700; flex-shrink:0; }
    :host ::ng-deep .lb-table .bot-avatar { background:color-mix(in srgb, var(--p-yellow-400) 18%, transparent); color:var(--p-yellow-400); }
    :host ::ng-deep .lb-table .you-tag { flex-shrink:0; font-size:0.6875rem; padding:0.0625rem 0.5rem; background:color-mix(in srgb, var(--p-yellow-400) 22%, transparent); color:var(--p-yellow-400); }

    .col-rank { width:2.75rem; }
    .gap-row .col-rank { text-align:center; }
    th.num { width:4.5rem; }
    th.hide-xs { width:4.5rem; }
    th.author { width:5.5rem; }
    .num { text-align:right; font-variant-numeric:tabular-nums; white-space:nowrap; }
    .strong { font-weight:700; }
    .gold { color:var(--p-yellow-400); }
    .muted-cell { color:var(--text-color-secondary); font-size:0.8125rem; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
    .who { display:flex; align-items:center; gap:0.5rem; min-width:0; }
    .who-name { font-weight:500; white-space:nowrap; overflow:hidden; text-overflow:ellipsis; }
    .rank { display:inline-flex; align-items:center; justify-content:center; min-width:1.5rem; height:1.5rem; padding:0 0.25rem; border-radius:999px; font-size:0.75rem; font-weight:700; color:var(--text-color-secondary); font-variant-numeric:tabular-nums; }
    .rank.gold { background:color-mix(in srgb, var(--p-yellow-400) 22%, transparent); color:var(--p-yellow-400); }
    .rank.silver { background:color-mix(in srgb, var(--p-surface-300) 22%, transparent); color:var(--p-surface-200); }
    .rank.bronze { background:color-mix(in srgb, var(--p-orange-400) 22%, transparent); color:var(--p-orange-400); }
    @media (max-width:479px) { .hide-xs { display:none; } }
  `],
})
export class LeaderboardComponent implements OnInit {

  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly transloco = inject(TranslocoService);
  readonly auth = inject(AuthService);

  private readonly lang = toSignal(this.transloco.langChanges$);

  /** Ranked players loaded so far, in rank order from #1. */
  readonly players = signal<LeaderboardPlayerEntry[]>([]);
  /** The rows just above and below the signed-in player, as ranked by the server. */
  readonly around = signal<LeaderboardPlayerEntry[]>([]);
  readonly me = signal<LeaderboardViewerEntry | null>(null);
  readonly achievers = signal<LeaderboardAchieverEntry[]>([]);
  readonly bots = signal<LeaderboardBotEntry[]>([]);
  readonly playerCount = signal<number>(0);
  readonly loading = signal<boolean>(true);
  readonly loadingMore = signal<boolean>(false);
  readonly profileData = signal<PlayerProfileResponse | null>(null);

  readonly board = signal<Board>('players');
  /** False: podium plus the reader's neighbourhood. True: the full ranking, page by page. */
  readonly expanded = signal<boolean>(false);

  readonly boardChoices = computed(() => {
    this.lang();
    return [
      { value: 'players' as Board, label: this.transloco.translate('leaderboard.players') },
      { value: 'achievers' as Board, label: this.transloco.translate('leaderboard.achievers') },
      { value: 'bots' as Board, label: this.transloco.translate('leaderboard.bots') },
    ];
  });

  /** True when the reader sits too low for the first rows, so the list jumps from the podium to them. */
  readonly canFocusOnMe = computed(() => {
    const rank = this.me()?.rank;
    return rank != null && rank > COMPACT_ROWS - 2 && this.around().length > 0;
  });

  readonly rows = computed<PlayerRow[]>(() => {
    const players = this.players();
    if (this.expanded()) return players.map((player) => ({ player }));
    if (!this.canFocusOnMe()) return players.slice(0, COMPACT_ROWS).map((player) => ({ player }));

    const byRank = new Map<number, LeaderboardPlayerEntry>();
    for (const p of [...players.slice(0, PODIUM_ROWS), ...this.around()]) byRank.set(p.rank, p);

    const rows: PlayerRow[] = [];
    let previous = 0;
    for (const player of [...byRank.values()].sort((a, b) => a.rank - b.rank)) {
      if (player.rank - previous > 1) rows.push({ gap: player.rank - previous - 1 });
      rows.push({ player });
      previous = player.rank;
    }
    return rows;
  });

  readonly shownCount = computed(() => this.rows().filter((r) => r.player).length);
  readonly nextPageSize = computed(() => Math.min(PAGE_SIZE, this.playerCount() - this.players().length));

  /** Share of ranked players the reader is in, rounded up so that it never overstates. */
  readonly topPercent = computed(() => {
    const rank = this.me()?.rank;
    const total = this.playerCount();
    if (rank == null || total === 0) return 100;
    return Math.min(100, Math.max(1, Math.ceil((rank / total) * 100)));
  });

  readonly progressPercent = computed(() => {
    const m = this.me();
    if (!m || m.gamesRequired === 0) return 0;
    return Math.min(100, (m.gamesPlayed / m.gamesRequired) * 100);
  });

  /** The nearest thing to play for: the player just ahead, or the one chasing when the reader leads. */
  readonly goal = computed((): Goal | null => {
    const m = this.me();
    if (!m || m.rank == null) return null;

    const known = [...this.players(), ...this.around()];
    const at = (rank: number) => known.find((p) => p.rank === rank);

    if (m.rank === 1) {
      const chaser = at(2);
      if (!chaser) return { key: 'leaderboard.goalLeaderAlone' };
      return { key: 'leaderboard.goalLeader', params: { name: chaser.displayName, points: m.rating - chaser.rating } };
    }

    const ahead = at(m.rank - 1);
    if (!ahead) return null;
    const points = ahead.rating - m.rating;
    if (points > 0) return { key: 'leaderboard.goalBehind', params: { name: ahead.displayName, points } };
    return { key: 'leaderboard.goalLevel', params: { name: ahead.displayName } };
  });

  ngOnInit(): void {
    this.api.getLeaderboard().subscribe({
      next: (res) => {
        this.players.set(res.players);
        this.around.set(res.around ?? []);
        this.me.set(res.me ?? null);
        this.achievers.set(res.topAchievers);
        this.bots.set(res.bots);
        this.playerCount.set(res.playerCount);
        this.loading.set(false);
      },
      error: () => {
        this.loading.set(false);
      },
    });
  }

  loadMore(): void {
    if (this.loadingMore()) return;
    this.loadingMore.set(true);
    this.api.getLeaderboardPlayers(this.players().length, PAGE_SIZE).subscribe({
      next: (page) => {
        // Ranks can shift between two requests; keep one row per rank
        const lastRank = this.players().at(-1)?.rank ?? 0;
        this.players.update((list) => [...list, ...page.filter((p) => p.rank > lastRank)]);
        this.loadingMore.set(false);
      },
      error: () => {
        this.loadingMore.set(false);
      },
    });
  }

  playRated(): void {
    this.router.navigate(['/'], { queryParams: { quick: 1 } });
  }

  isMe(playerId: string): boolean {
    return this.me()?.playerId === playerId;
  }

  /** The reader's own row carries their real name, even when their Elo is hidden from others. */
  nameOf(entry: { playerId: string; displayName: string }): string {
    return this.isMe(entry.playerId) ? (this.auth.user()?.displayName ?? entry.displayName) : entry.displayName;
  }

  fmt(value: number): string {
    return value.toLocaleString(this.lang() ?? undefined);
  }

  rankClass(rank: number): string {
    return rank === 1 ? 'gold' : rank === 2 ? 'silver' : rank === 3 ? 'bronze' : '';
  }

  openProfile(playerId: string): void {
    this.api.getLeaderboardProfile(playerId).subscribe({
      next: (profile) => this.profileData.set(profile),
    });
  }

  closeProfile(): void {
    this.profileData.set(null);
  }
}
