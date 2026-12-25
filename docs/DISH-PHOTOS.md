# Dish photos

Dish cards on the order screens show a photo. Head office adds its own in **Menu & supply, Central menu, Edit**. Until then, these common dishes show a stock photo, matched by the dish's exact name. Any other dish shows its initials until it gets a photo.

- Customers see the photos too, on the website, the table QR menu and the customer app. While any dish on the page has a stock photo, a line says that photos are for illustration, because a customer could take one for the dish they will get. The line goes once every dish shown has your own photo.
- **Remove** takes the photo away for good: the stock one doesn't come back.
- The browser makes a photo smaller before sending it, and drops the location a phone saves inside it.
- Uploaded photos sit with the other uploads, so the nightly backup covers them.

## Where the stock photos come from

All are photographs from Unsplash, downloaded 2026-12-25. The [Unsplash licence](https://unsplash.com/license) allows free commercial use without credit; the photographers are named here anyway. The files are in `backend/src/Franchise.Api/Assets/dishes`.

| Dish | File | Photographer | Note |
|---|---|---|---|
| Classic veg burger | `classic-veg-burger.jpg` | [Zoshua Colah](https://unsplash.com/photos/veggie-burger-with-tomato-and-cheese-mBdGdycNse8) |  |
| Crispy chicken burger | `crispy-chicken-burger.jpg` | [Eiliv Aceron](https://unsplash.com/photos/burger-on-white-and-red-paper-5nvt9BrLaAc) |  |
| Paneer tikka burger | `paneer-tikka-burger.jpg` | [Lefteris kallergis](https://unsplash.com/photos/selective-focus-photography-of-burger-on-top-of-table-rbcvIrxw6KA) | A crumbed vegetarian-style burger; no free photo of a paneer burger was found |
| Margherita pizza | `margherita-pizza.jpg` | [Aurélien Lemasson-Théobald](https://unsplash.com/photos/round-cooked-pizza-x00CzBt4Dfk) |  |
| Chicken tikka pizza | `chicken-tikka-pizza.jpg` | [Chad Montano](https://unsplash.com/photos/pizza-on-chopping-board-MqT0asuoIcU) | A chicken, onion and coriander pizza |
| Chicken biryani bowl | `chicken-biryani-bowl.jpg` | [Mario Raj](https://unsplash.com/photos/a-white-bowl-filled-with-rice-and-meat-ysmeQt1dzcw) |  |
| Paneer rice bowl | `paneer-rice-bowl.jpg` | [Pavan Reddy](https://unsplash.com/photos/fried-rice-with-tofu-and-vegetables-in-a-bowl--4V4SjHPPDk) | Described there as tofu, which looks the same |
| Peri peri fries | `peri-peri-fries.jpg` | [Kashish Lamba](https://unsplash.com/photos/a-metal-cup-filled-with-french-fries-on-top-of-a-table-nrnrEUKCyT4) |  |
| Cold coffee | `cold-coffee.jpg` | [Winston Chen](https://unsplash.com/photos/iced-coffee-with-milk-and-ice-in-a-glass-nIZl9PuwMXk) |  |
| Chicken momo | `chicken-momo.jpg` | [kabita Darlami](https://unsplash.com/photos/a-white-plate-topped-with-dumplings-next-to-a-cup-of-sauce-90SXZzJpySc) | The filling can't be seen |
| Veg momo | `veg-momo.jpg` | [Ramanpreet Singh](https://unsplash.com/photos/a-couple-of-bowls-with-food-in-them-xuFAsfnsnM0) | The filling can't be seen |
| Dal bhat set | `dal-bhat-set.jpg` | [Zoshua Colah](https://unsplash.com/photos/a-plate-of-rice-and-various-south-asian-dishes-_WQ1qARALg4) |  |
| Thakali chicken set | `thakali-chicken-set.jpg` | [Abhishek Sanwa Limbu](https://unsplash.com/photos/cooked-rice-with-vegetables-on-plate-5Q-7kgG7xbo) | A Nepali set meal |
| Milk tea | `milk-tea.jpg` | [Ananthan Chithiraikani](https://unsplash.com/photos/a-plate-of-food-that-includes-bread-and-drinks-Aug2nVY2x4o) |  |

To add one: put an 800 by 533 JPEG there, add its name to `Samples` in `DishPhotos.cs`, and add a row here.
