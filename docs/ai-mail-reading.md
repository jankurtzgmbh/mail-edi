# Reading freely written mails

Some partners write orders by hand, without labels or a fixed layout. For them a profile can set `"items": { "byAi": true }`.

## What the model does

It is a decision model: it only chooses among given options and writes no text. MailEDI asks which line of the mail is the name, the street, the postcode with city, the country, the commission and the order number, and which line states the quantity of each number that looks like an article. Every value of the order is then taken from the mail itself.

## When an order is held

- An answer is less probable than `minProbability`.
- Name, street and postcode do not stand together as one address block.
- A number that can be an article, or a line with a quantity, does not end up in a position.
- A quantity does not stand next to its article.
- The mail carries an attachment that is not read, or `ai.json` is missing.

A delivered order always carries the note that it was read by AI. Without an order number, the commission is written as `Kom. <name>`.

If the model cannot be reached, the mail gets no tag and the next run takes it up again. The preview of the administration app does not ask the model yet, so it shows such a mail as held.

Only mails of senders with such a profile are sent to the model: never those of unknown senders, replies or partners in draft.

## Set up in Azure

1. Create a Microsoft Foundry resource in Sweden Central or Spain Central.
2. Deploy `Microsoft-Decision-1.1` with the deployment type **Data Zone Standard**. Global Standard may process data outside the EU. MailEDI cannot check this.
3. Give the app registration of the mailbox the role **Cognitive Services User** on the resource. It signs in with the same certificate, so there is no key to store.
4. Write `ai.json` into the configuration folder, beside `mailbox.json`:

```json
{
  "endpoint": "https://<resource>.services.ai.azure.com",
  "deployment": "<deployment name>",
  "minProbability": 0.9
}
```

## Open

- The interface has not been run against Azure yet.
- How well the model reads German mails is not documented. Try real mails on a partner in `Trial` first.
