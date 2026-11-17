# Settings

Settings is where you choose how Olympus looks on this computer, edit your own profile and change your own password.

## Who can see it

Every account sees Settings, whatever its access level (Administrator, Physicist or Client). Mode, colours and text size belong to this computer. Profile and password belong to your account.

## Change the mode and colours

1. Open **Settings**.
2. Under **Appearance**, choose a **Mode**: **Dark**, **Light** or **System**. **System** follows your operating system's light or dark setting.
3. Under **Colours**, click a swatch card to pick a colour family. Each card shows three sample colours and the family's name. The colours change only the palette; text size and layout stay the same.

The mode and the colours are applied and saved straight away. The page also shows the folder where you can add your own colours as a theme file (restart Olympus afterwards).

## Change the text size

1. Under **Appearance**, drag the **Text size** slider. The percentage beside the label shows the value, and the line under the slider shows the **Current scale**.
2. Click **Apply**. It is not applied while you drag, so the page does not resize under the slider.
3. Open **Advanced** to choose **UI scale**: **Automatic (fit the screen)** (the slider goes from 70 to 150 %, on top of a size Olympus fits to your screen) or **Fixed size** (the slider goes from 50 to 200 %; 100 % is the size Olympus was designed at).
4. In **Advanced**, tick **Full screen (no window frame)** if you want Olympus to start that way, then click **Apply**.

Click **Reset to Defaults** to go back to automatic scaling at 100 %, then **Apply** to keep it. **Apply** is available only when something has changed. Text size and Full screen change when you press **Apply**.

## Edit your profile

1. Under **Your profile**, change **Title**, **First name**, **Last name**, **Role** (your job title), **Email**, **Phone** or **Office**.
2. Click **Save Profile**.

Your **Username** and access level cannot be changed here. An administrator changes usernames on the [Admin](admin.md) page.

## Change your password

1. Under **Password**, enter your **Current password**.
2. Enter a **New password** and repeat it in **Confirm new password**.
3. Click **Change Password**.

A new password needs at least 5 characters and cannot start or end with a space. If you were sent here with the message "Your account is using a default or temporary password. Please choose a new one.", this is where you do it (see the [README](README.md) for signing in).

## Choose where simulations run

Physicists and administrators see a **Simulation** panel. Under its **Compute** heading, **Auto** runs simulated
acquisitions and reconstructions on the GPU when this computer has one that works, and **CPU only** always uses the CPU. The line under it shows the GPU's state, and **Try the GPU Again** checks it
again. This belongs to the computer. See [Simulation › GPU or CPU](simulation.md#gpu-or-cpu) for what runs where.

## Find the data folder and version

Under **About Olympus** you can read the **Version**, the **Data folder**, the **Database** file and the **Display settings** file. Click **Open Data Folder** to open the data folder in your file manager.

## Messages and problems

| Message | What it means | What to do |
|---|---|---|
| Display settings applied | Your display choices were saved. | Nothing. |
| Applied, but the settings file could not be saved | The new size works now but will be lost on restart. | Check that the data folder is writable, then click **Apply** again. |
| Profile saved | Your profile changes were saved. | Nothing. |
| Enter your current password. | The **Current password** box is empty. | Type your current password. |
| Passwords need at least 5 characters. / Passwords can't start or end with a space. / Enter a password. | The new password is not acceptable. | Choose another. |
| The new passwords don't match. | The two new password boxes differ. | Retype both. |
| Password changed | Done. | Nothing. |
| The data folder could not be opened. | Olympus could not start your file manager. | Open the folder by hand using the path shown. |

If the current password is wrong, a message from the password check appears under the password boxes.

## Related pages

- [Admin](admin.md) — administrators create accounts and reset passwords.
- [README](README.md) — signing in and the forced password change.
