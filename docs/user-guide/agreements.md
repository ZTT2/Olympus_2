# Agreements

Agreements shows what each client pays for: the tests, how often, the price and the day the agreement renews. From there you make quotes and invoices. Olympus keeps the list. It sends no invoice by itself and takes no payment.

## Who can see it

| Account | Agreements | Prices, quotes and invoices |
|---|---|---|
| Administrator | Sees and changes all | Sees and changes all |
| Physicist | Sees what is included, how often and when it renews | Only when an administrator turns on **Physicists see prices, quotes and invoices** in **Money Settings…** |
| Trainee, Client | Never | Never |

The sync service keeps this rule too: while the setting is off, a physicist's computer gets no prices. If an administrator and a physicist share one computer, the prices leave it when the physicist's account syncs.

## Add an agreement

1. Open **Agreements** and click **Add Agreement…**.
2. Choose the client: a site, or a site group. An agreement of a group counts for every site in it and in the groups below it. When a site has an agreement of its own too, the nearest one counts.
3. Type the first day, the last day and the notice period in days.
4. Add a line for each thing that is included: what it covers (one unit, a modality or every unit), how many times a year, and the price per test, visit or year.

From the first day of the notice period the agreement is in the notification centre and on the **Agreement** card of the site's Overview. It stays there for 30 days after the agreement ends. Click **Renew…** to set a new last day; the prices stay as they are.

## Mark work outside the agreement

1. Open the site's **⋯** menu and choose **Agreement of a Visit…**, or click **Agreement…** in the Visit Summary of a survey.
2. Choose the day. Each test shows the line that includes it, or why no line does.
3. Type the reason and click **Mark as Outside** on the visit or on one test.

A mark never stops a test. It shows on the draft invoice, so that you can agree on the price with the client.

## Make a quote

1. Open the **Quotes** tab and click **New Quote…**, or click **Make Quote…** on an agreement.
2. Check the lines. Tick **Work** on a line that must become planned work.
3. Click **Issue…**, save the PDF with **Save PDF…** and send it yourself.
4. When the client answers, choose **Accepted…** or **Declined…**. An accepted quote makes one task on the board's Backlog for each line of work.

## Make an invoice

1. Open the **Invoices** tab and click **New Invoice…**.
2. Choose the client. Olympus lists the completed visits of the last 12 months that are on no invoice. A visit can be on one invoice only.
3. Tick the visits and click **Continue**. The prices come from the agreement of that day. A test that no line covers gets no price and says why: type the price.
4. Check the draft and click **Issue…**. The invoice gets its number and is locked.
5. Save the PDF and send it yourself. Then choose **Mark as Sent…**, and **Mark as Paid…** with the date and a reference when the money is there.

**Draft** shows in place of the number until the invoice has one. On a computer that syncs, the sync service gives the number, so two computers never use the same one.

To correct an issued invoice, open **Correct** and choose **Credit Note…**, or **Void…** and type the reason. You cannot edit or delete an issued invoice. After a void or a full credit, its visits can go on a new invoice.

**Outstanding** at the top is the sum of the issued invoices that are not paid, less their credits.

## Money settings

**Money Settings…** holds the currency, one optional tax with its label, the days to pay, the first numbers and the payment text on the invoice. Each line is rounded to the smallest unit of the currency, and the total is the sum of the rounded lines. The numbers follow each other. In rare cases, for example after the sync service was restored from a backup, another document already has the number of your invoice. Olympus does not change your number: it shows the invoice under Sync Conflicts. Click **Back to Draft** on the Agreements page and issue it again to give it a new number, and send the new one to the client.

Do not type a bank account or card number of a client anywhere in Olympus. A text with a card number is not saved.

## Visit expenses

Record parking, hotel and meals with a photo of the receipt:

1. Open the site's **⋯** menu and choose **Visit Expenses…**. You also find it in the Visit Summary of a survey and in Visit Mileage.
2. Choose the day, the kind and the amount.
3. Click **Receipt Photo…** if you have one. Olympus makes the photo smaller and removes its location before it keeps it.
4. Click **Add Expense**.

You see your own expenses and their history; administrators see all. You can change or delete your own expense at any time. **Mileage Export** on the Dashboard lists them as their own lines.

A scheduled Mileage export sends the mileage only. To send the expenses too, open the schedule, tick **Send the visit expenses too** and save it.

## Capital plan

**Capital Plan…** in a site's **⋯** menu, or under **Export** of a site group, lists each unit with its age, end of support, failure trend and the year to replace it. Click **Save PDF…** for a report that you can give to the client.

Nothing is guessed. The end of support comes from the reference model or from what your staff typed, with its source. Where nobody knows it, the report says "not known". The replace-by year says which rule it comes from. Type another year with a reason to change it.
