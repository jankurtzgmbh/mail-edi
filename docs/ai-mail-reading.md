# Reading freely written mails

Some partners write orders by hand, without labels or a fixed layout. For them a profile can set `"items": { "byAi": true }`.

## How a mail is read

1. A small **text model** reads the mail. MailEDI asks which line is the name, the street, the postcode with city, the country, the commission and the order number, and which line states the quantity of each number that looks like an article. It answers with line keys only, so every value of the order is taken from the mail itself.
2. The **fixed checks** below run.
3. A **decision model** checks the finished order against the mail: is it a new order, is this the delivery address, are these all the articles, and is each article ordered in this quantity. Two different models make it less likely that a mistake passes twice.

## When an order is held

- The text model says it is not sure.
- Name, street and postcode do not stand together as one address block.
- A number that can be an article, or a line with a quantity, does not end up in a position.
- A quantity does not stand next to its article.
- The decision model does not answer a check with yes, or with a probability below `minProbability`.
- The mail carries an attachment that is not read, or `ai.json` is missing.

A delivered order always carries the note that it was read by AI. Without an order number, the commission is written as `Kom. <name>`.

If a model cannot be reached, the mail gets no tag and the next run takes it up again. The preview of the administration app does not ask the models yet, so it shows such a mail as held.

Only mails of senders with such a profile are sent to the models: never those of unknown senders, replies or partners in draft.

## Set up in Azure

1. Create a Microsoft Foundry resource in Sweden Central or Spain Central.
2. Deploy two models, both with the deployment type **Data Zone Standard**. Global Standard may process data outside the EU. MailEDI cannot check this.
   - a small text model that supports structured outputs, for example `gpt-5-mini` (check in the portal that it is offered as Data Zone Standard in your region),
   - `Microsoft-Decision-1.1`.
3. Give the app registration of the mailbox the role **Cognitive Services User** on the resource. It signs in with the same certificate, so there is no key to store.
4. Write `ai.json` into the configuration folder, beside `mailbox.json`:

```json
{
  "endpoint": "https://<resource>.services.ai.azure.com",
  "reader": "<deployment name of the text model>",
  "checker": "<deployment name of the decision model>",
  "minProbability": 0.9
}
```

## Open

- Neither interface has been run against Azure yet.
- How well the models read German mails has to be tried. Use a partner in `Trial` first.
