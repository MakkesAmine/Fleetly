import { httpResource } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButton } from '@angular/material/button';
import { Api, kept } from '../../core/api';
import type { InvitationLink, MemberDto, MemberRole, TeamDto } from '../../core/api.types';
import { Format } from '../../core/format';
import { I18n } from '../../core/i18n';
import { Labels } from '../../core/labels';
import { pageTitle } from '../../core/page-title';
import { Session } from '../../core/session';
import { Ask } from '../../ui/ask';
import { Avatar } from '../../ui/avatar';
import { Say } from '../../ui/say';
import { Office } from '../office';

const ROLES: MemberRole[] = ['Employee', 'Admin'];

@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [Avatar, MatButton],
  template: `
    <div class="fl-page-head">
      <div>
        <h1>{{ t('Équipe', 'Team') }}</h1>
        <p>
          {{
            t(
              'Un employé gère les locations et l’atelier. Un administrateur voit aussi les prix, l’argent et l’équipe.',
              'An employee runs the rentals and the workshop. An administrator also sees prices, money and the team.'
            )
          }}
        </p>
      </div>
    </div>
    <ul>
      @for (member of team()?.members; track member.userId) {
        <li class="fl-sheet">
          <fl-avatar [name]="member.name" [src]="photo(member)" />
          <div class="who">
            <strong>{{ member.name }}</strong>
            <span class="fl-quiet"
              >{{ member.email }}<br />{{ member.phone || t('Pas de téléphone', 'No phone') }}</span
            >
          </div>
          <label class="fl-label"
            >{{ t('Poste', 'Job')
            }}<input
              #job
              class="fl-input"
              type="text"
              maxlength="60"
              [value]="member.jobTitle"
              [attr.aria-label]="t('Poste de', 'Job of') + ' ' + member.name"
              (change)="change(member, member.role, job.value.trim())"
          /></label>
          <label class="fl-label"
            >{{ t('Droits', 'Access') }}
            <select
              #role
              class="fl-input"
              [attr.aria-label]="t('Rôle de', 'Role of') + ' ' + member.name"
              (change)="change(member, $any(role.value), member.jobTitle, role)"
            >
              @for (key of roles; track key) {
                <option [value]="key" [selected]="key === member.role">
                  {{ labels.role(key) }}
                </option>
              }
            </select></label
          >
          <p class="fl-row fl-spread">
            <span class="fl-quiet"
              >{{ t('Depuis le', 'Since') }} {{ format.shortDay(member.since) }}</span
            >
            @if (member.userId !== session.account()?.id) {
              <button type="button" class="fl-link" (click)="remove(member)">
                {{ t('Retirer', 'Remove')
                }}<span class="fl-visually-hidden"> {{ member.name }}</span>
              </button>
            }
          </p>
        </li>
      }
    </ul>
    <section class="fl-sheet fl-stack">
      <h2>{{ t('Inviter quelqu’un', 'Invite someone') }}</h2>
      <div class="fl-row entry">
        <label class="fl-label"
          >E-mail<input
            #mail
            class="fl-input"
            type="email"
            [value]="email()"
            (input)="email.set(mail.value)"
        /></label>
        <label class="fl-label">
          {{ t('Rôle', 'Role') }}
          <select #chosen class="fl-input" (change)="role.set($any(chosen.value))">
            @for (key of roles; track key) {
              <option [value]="key" [selected]="key === role()">{{ labels.role(key) }}</option>
            }
          </select>
        </label>
        <button matButton="filled" [disabled]="!mail.validity.valid || !email()" (click)="invite()">
          {{ t('Envoyer l’invitation', 'Send the invitation') }}
        </button>
      </div>
      @if (link()) {
        <div class="fl-notice" role="status">
          <p>
            {{
              t(
                'L’invitation part par e-mail. Vous pouvez aussi donner ce lien vous-même : il n’est montré qu’une fois, et ne sert qu’à cette adresse.',
                'The invitation is sent by email. You can also give this link yourself: it is shown only once, and works only for that address.'
              )
            }}
          </p>
          <p class="link">{{ link() }}</p>
          <button type="button" class="fl-link" (click)="copy()">
            {{ t('Copier le lien', 'Copy the link') }}
          </button>
        </div>
      }
      @for (invitation of team()?.invitations; track invitation.id) {
        <p class="fl-row fl-spread">
          <span
            >{{ invitation.email }}, {{ labels.role(invitation.role) }},
            {{ t('valable jusqu’au', 'valid until') }}
            {{ format.moment(invitation.expiresAt) }}</span
          >
          <button type="button" class="fl-link" (click)="cancel(invitation.id)">
            {{ t('Annuler l’invitation', 'Cancel the invitation') }}
          </button>
        </p>
      }
    </section>
  `,
  styles: `
    ul {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 330px), 1fr));
      gap: 16px;
      margin: 0;
      padding: 0;
      list-style: none;
    }
    li {
      display: grid;
      grid-template-columns: auto minmax(0, 1fr);
      gap: 13px 16px;
      align-items: center;
    }
    li > :not(fl-avatar, .who) {
      grid-column: 1 / -1;
    }
    fl-avatar {
      --size: 64px;
    }
    .who strong {
      display: block;
      font: 720 21px/1.2 var(--fl-display);
    }
    .who span {
      font-size: 15px;
      line-height: 1.4;
      overflow-wrap: anywhere;
    }
    section {
      margin-top: 26px;
    }
    .entry {
      align-items: flex-end;
    }
    .entry label:first-child {
      flex: 1 1 260px;
    }
    .link {
      margin: 8px 0;
      font-weight: 600;
      overflow-wrap: anywhere;
    }
  `,
})
export default class Team {
  private readonly api = inject(Api);
  private readonly ask = inject(Ask);
  private readonly say = inject(Say);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly session = inject(Session);
  private readonly office = inject(Office);
  protected readonly roles = ROLES;
  private readonly resource = httpResource<TeamDto>(() =>
    this.office.slug() ? this.office.api('team') : undefined,
  );
  protected readonly team = kept(this.resource);
  protected readonly email = signal('');
  protected readonly role = signal<MemberRole>('Employee');
  protected readonly link = signal('');

  constructor() {
    pageTitle(() => this.t('Équipe', 'Team'));
  }

  protected photo = (member: MemberDto) =>
    member.photoVersion
      ? this.office.api(`team/${member.userId}/photo?v=${member.photoVersion}`)
      : null;

  protected async change(
    member: MemberDto,
    role: MemberRole,
    jobTitle: string,
    field?: HTMLSelectElement,
  ): Promise<void> {
    if (
      await this.say.after(
        this.api.put(this.office.api(`team/${member.userId}`), { role, jobTitle }),
        this.t('Équipe mise à jour.', 'Team updated.'),
      )
    )
      this.resource.reload();
    else if (field) field.value = member.role;
  }

  protected async remove(member: MemberDto): Promise<void> {
    const yes = await this.ask.confirm({
      title: `${this.t('Retirer', 'Remove')} ${member.name} ?`,
      text: this.t(
        'Cette personne ne verra plus rien de l’agence, dès maintenant. Son compte reste.',
        'This person will no longer see anything of the agency, from now on. Their account stays.',
      ),
      yes: this.t('Retirer', 'Remove'),
      serious: true,
    });
    if (yes && (await this.say.after(this.api.delete(this.office.api(`team/${member.userId}`)))))
      this.resource.reload();
  }

  protected async invite(): Promise<void> {
    try {
      const { token } = await this.api.post<InvitationLink>(this.office.api('team/invitations'), {
        email: this.email().trim(),
        role: this.role(),
      });
      this.link.set(new URL(`invitation/${token}`, document.baseURI).href);
      this.email.set('');
      this.resource.reload();
    } catch (error) {
      this.say.failed(error);
    }
  }

  protected async copy(): Promise<void> {
    await navigator.clipboard.writeText(this.link());
    this.say.done(this.t('Lien copié.', 'Link copied.'));
  }

  protected async cancel(id: string): Promise<void> {
    if (await this.say.after(this.api.delete(this.office.api(`team/invitations/${id}`))))
      this.resource.reload();
  }
}
