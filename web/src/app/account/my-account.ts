import { ChangeDetectionStrategy, Component, inject, linkedSignal, signal } from '@angular/core';
import { form, FormField, FormRoot, minLength, required } from '@angular/forms/signals';
import { MatButton } from '@angular/material/button';
import { Router, RouterLink } from '@angular/router';
import { Format } from '../core/format';
import { I18n } from '../core/i18n';
import { Labels } from '../core/labels';
import { pageTitle } from '../core/page-title';
import { Session } from '../core/session';
import { squarePhoto } from '../core/square-photo';
import { Avatar } from '../ui/avatar';
import { Field } from '../ui/field';
import { Ground } from '../ui/ground';
import { Icon } from '../ui/icon';
import { LanguageSwitch } from '../ui/language-switch';
import { Logo } from '../ui/logo';
import { Say } from '../ui/say';
import { CodeForm } from './code-form';

/** Who I am, for the agency where I rent as for the one where I work. */
@Component({
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    Avatar,
    CodeForm,
    Field,
    FormField,
    FormRoot,
    Ground,
    Icon,
    LanguageSwitch,
    Logo,
    MatButton,
    RouterLink,
  ],
  templateUrl: './my-account.html',
  styleUrl: './my-account.scss',
})
export default class MyAccount {
  private readonly say = inject(Say);
  private readonly router = inject(Router);
  protected readonly t = inject(I18n).t;
  protected readonly format = inject(Format);
  protected readonly labels = inject(Labels);
  protected readonly session = inject(Session);
  protected readonly today = this.format.today();
  protected readonly sending = signal(false);

  protected readonly profile = form(
    linkedSignal(() => {
      const account = this.session.account();
      return {
        fullName: account?.fullName ?? '',
        phone: account?.phone ?? '',
        birthDate: account?.birthDate ?? '',
        address: account?.address ?? '',
        city: account?.city ?? '',
      };
    }),
    (path) => {
      required(path.fullName);
      minLength(path.fullName, 2);
    },
    {
      submission: {
        action: async (field) => {
          const { birthDate, ...rest } = field().value();
          await this.say.after(
            this.session.saveProfile({ ...rest, birthDate: birthDate || null }),
            this.t('Profil enregistré.', 'Profile saved.'),
          );
        },
      },
    },
  );

  private readonly passwords = signal({ current: '', next: '' });
  protected readonly password = form(
    this.passwords,
    (path) => {
      required(path.current);
      required(path.next);
      minLength(path.next, 10);
    },
    {
      submission: {
        action: async (field) => {
          const { current, next } = field().value();
          if (
            await this.say.after(
              this.session.changePassword(current, next),
              this.t('Mot de passe changé.', 'Password changed.'),
            )
          )
            this.password().reset({ current: '', next: '' });
        },
      },
    },
  );

  protected readonly deletion = form(signal({ password: '' }), (path) => required(path.password), {
    submission: {
      action: async (field) => {
        if (
          await this.say.after(
            this.session.deleteAccount(field().value().password),
            this.t('Votre compte est supprimé.', 'Your account is deleted.'),
          )
        )
          await this.router.navigate(['/']);
      },
    },
  });

  constructor() {
    pageTitle(() => this.t('Mon compte', 'My account'));
  }

  protected async take(input: HTMLInputElement): Promise<void> {
    const file = input.files?.[0];
    input.value = '';
    if (!file) return;
    this.sending.set(true);
    let photo: Blob;
    try {
      photo = await squarePhoto(file);
    } catch {
      this.sending.set(false);
      this.say.done(
        this.t(
          'Cette image ne peut pas être lue. Choisissez une photo JPEG, PNG ou WebP.',
          'This image cannot be read. Choose a JPEG, PNG or WebP photo.',
        ),
      );
      return;
    }
    await this.say.after(
      this.session.savePhoto(photo),
      this.t('Photo enregistrée.', 'Photo saved.'),
    );
    this.sending.set(false);
  }

  protected drop = () =>
    this.say.after(this.session.removePhoto(), this.t('Photo retirée.', 'Photo removed.'));

  protected async leave(): Promise<void> {
    await this.session.signOut();
    await this.router.navigate(['/']);
  }
}
