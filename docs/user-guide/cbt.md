# CBT

CBT is the practice's shared training library of written and video content. It has two libraries, **Medical** and **Physics**. Each library is a page that holds sections and content; each section opens its own page, which can hold further sections, as deep as you need.

## Who can see it

CBT is in the EDUCATION AND TRAINING group of the sidebar. Administrators, physicists and trainees see it. Administrators and physicists add, edit, order and delete content; trainees read it. Client accounts do not see CBT.

## Find your way

1. Open **CBT**. The page opens on two cards, **Medical** and **Physics**, with how many sections and items each holds. Next time, CBT opens where you left it.
2. Click a card to open that library. Its page is one list, in order: sections are rows with their counts, and content shows in full.
3. Click a section row to go into it.
4. The **breadcrumb** at the top (for example CBT › Physics › CT › Dose) shows where you are. Click any step to go back to it. Alt+Up goes one step up.
5. Above the page, three panels open and close with a click on their title:
   - **Search** looks through both libraries: titles, text, attached file names and web addresses. Every word you type must match. Click a result to open the page that holds it. The **×** clears the search.
   - **Recently viewed** shows the last pages you opened (up to six). It is kept for your account on this computer.
   - **Browse** shows both libraries and every section as a tree. Click a line to open that page.
6. **Page** and **Cards** (top right) change the view. **Page** is the list. **Cards** shows each section as a large card (its picture, icon or initials, in its colour); click a card to open that section. Under the cards, the content of the page shows as compact rows. **Show Descriptions** adds one line of description under each row. Your choices are kept for your account.
7. In the **Cards** view, the **side panel** at the right shows the row you click: a preview, who added it and when, and its addenda as coloured dots. Click a dot to preview that addendum. **Open** (or a double click on the row) opens the item. The **×** closes the panel to a thin strip; click the strip to open it again. With the panel closed, a click on a row opens it.
8. The reload button (F5) reads the library again. A change synced from another computer shows by itself.

## Read and watch

- **Text** shows on the page with its headings, lists and links. A text written in Typst shows as white pages, with its maths, tables and figures. Click a link to open it in the browser. You can select and copy the text. Files attached to the text show under it: click one to open it (a video plays, a PDF or picture opens in Olympus).
- **Video:** click **Play Video**. A video file plays inside Olympus: play and pause (Space or a click on the picture), the position bar, 10 seconds back and on (Left and Right), sound on and off (M) and the volume. **Open in the computer's own player** hands it to this computer's video player. If Olympus cannot play it, it opens in that player by itself. A web video (YouTube, Vimeo …) opens in the browser.
- **Sound:** click **Play Sound**. It plays in the same player as a video.
- **Picture** shows on the page.
- **File:** click **Open File**. A PDF opens in Olympus; other files open in their own program.
- **Link:** click **Open in Browser**.
- **Addenda:** extra material under an item shows as a list headed **ADDENDA**. Click a line to open it in place; click it again to close it.

A file that has not reached this computer yet says "The file is not on this computer yet". It comes down with the next sync.

## Add content (administrators and physicists)

1. Open the library or section where the content goes.
2. Click **Add** and choose **Section**, **Text**, **Video**, **Sound**, **Picture**, **File** or **Web Link**. The **Add to this page** bar under the page has the same buttons. On an empty page you can also click **Add Section**, **Add Text** or **Add Video**.
3. Enter a **Title** (required) and the fields for that kind:
   - **Section:** an optional **Description**, an **Icon**, a **Colour** and a picture. Icons that fit the title show first under **Suggested for the title**; **Search icons** finds others. The picture shows across the top of the section's card, with the icon over it. A section with no icon and no picture shows its initials. The **Preview** at the right shows the card as it will look.
   - **Text:** choose **Markdown** (simple formatting) or **Typst** (maths, tables and figures, shown as white pages). The preview shows first; **Edit Source** opens the text box beside it, and **Hide Source** closes it. Write in the text box. The toolbar adds **Bold** (Ctrl+B), **Italic** (Ctrl+I), a **Heading**, a **Bulleted list**, a **Numbered list** and a **Web link** (Ctrl+K). You can also type the marks yourself: `## ` starts a heading, `- ` a bulleted line, `1. ` a numbered line, `**bold**`, `*italic*`, `[text](https://…)`. In Typst the toolbar also adds **Maths**, a **Table** and a **Figure** from an attached picture. Typst errors show under the text box, each with its line; the preview then says **Out of date** and keeps the last version that worked. A Typst text with errors cannot be saved. **Attach Files** adds handouts, pictures or videos under the text (no DICOM files); the **×** on a file removes it when you save.
   - **Video:** **Choose File** (MP4, MOV, AVI, WMV, MKV, WebM, MPEG) or enter a **Web address**, and an optional **Caption**.
   - **Sound:** **Choose File** (MP3, WAV, M4A, AAC, FLAC, OGG, Opus, WMA), and an optional **Caption**.
   - **Picture** or **File:** **Choose File**, and an optional **Caption**.
   - **Web Link:** the **Web address** (it starts with https:// or http://), and an optional **Caption**.
4. Click **Save** (Ctrl+S). The new item goes at the end of the page.

To add an **addendum** under an item, click the plus button at the right of the item's title (tooltip **Add an addendum**), or **Add Addendum** in the side panel, and choose its kind. An addendum can be any kind except a section. An addendum cannot have addenda of its own.

Files are copied into Olympus and sync to the other computers, up to 512 MB each. For a longer video, compress it or add it as a web address.

## Change, order and delete

- **Edit** (pencil) opens the item in the same form. To change a section's own title or description from inside it, use **⋯ › Edit section…**.
- **Drag** an item by its handle (the dots on its left) to a new place on the page. A line shows where it goes.
- **Move up** and **Move down** (arrows) also change the order.
- **Delete** (bin) asks first. Deleting a section deletes everything in it; deleting an item deletes its attached files and its addenda. The message says how much. Inside a section, **⋯ › Delete section…** deletes the section you are on and returns to the page above.

## Messages

| Message | What to do |
|---|---|
| Enter a title. | Type a title. |
| Choose a video file or enter a web address. | A video needs one of the two. |
| Enter a web address that starts with https:// (or http://). | Correct the address. |
| This file is … MB. The CBT library takes files up to 512 MB … | Compress the file, or add the video as a web address. |
| The CBT library does not take DICOM files … | DICOM files can hold patient details. Save the image as a picture with no patient details, then add the picture. |
| A video (picture, file) takes these file types: … | Choose a file of a type in the list. Programs and shortcuts are never taken. |
| The Typst text has errors, listed under the text. Fix them before saving. | Correct each line the list names. The preview shows the last version that worked until then. |
| An addendum goes under a text, video, picture, file or link on a page, not under another addendum. | Add it under the item on the page instead. |
| The file is not on this computer yet. … | Wait for the next sync, then try again. |
| Trainee accounts can't change this. … | Ask an administrator or physicist to make the change. |
| This item no longer exists. Another computer may have deleted it. | Press F5 to reload. |
