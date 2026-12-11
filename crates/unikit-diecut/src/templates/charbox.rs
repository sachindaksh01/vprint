//! Character treat boxes (animals, Christmas characters) and character desk calendars.
//!
//! Treat box: a straight-tuck carton (glue · back · side · front · side) whose front panel rises
//! into the character's head; the top lid on the back panel tucks in behind the head.
//! Desk calendar: a tent stand with a card ledge, a head card glued to the back so it peeks over
//! the ridge, and the month cards. Proportions are Vprint's own (UNVERIFIED).

use super::kit::{self, Body};
use super::{Template, heads, measure_param, outer};
use crate::geom::{self, P};
use crate::model::Draft;
use crate::params::{self, IN, ParamSpec, Params};

pub struct CharBox {
    pub id: &'static str,
    pub name: &'static str,
    pub shape: &'static str,
    pub size: [f64; 3],
}

impl Template for CharBox {
    fn id(&self) -> &'static str {
        self.id
    }
    fn name(&self) -> &'static str {
        self.name
    }
    fn summary(&self) -> &'static str {
        "Treat box whose front panel is the character's head; the lid tucks in behind it."
    }
    fn params(&self) -> Vec<ParamSpec> {
        let [l, w, h] = self.size;
        vec![
            params::len("L", "Width (L)", "Dimensions", l, 1.0, 8.0, "Front panel width — the head scales with it."),
            params::len("W", "Depth (W)", "Dimensions", w, 0.75, 8.0, "Side panel width."),
            params::len("H", "Height (H)", "Dimensions", h, 1.0, 10.0, "Body height below the head."),
            measure_param(),
            params::count("headSize", "Head size (%)", "Character", 100.0, 60.0, 140.0, "Scales the head above the front panel."),
            params::len("glue", "Glue flap", "Flaps", 0.5, 0.25, 1.0, ""),
            params::len("tongue", "Tuck tongue", "Flaps", 0.0, 0.0, 1.5, "0 = automatic."),
            kit::end_choice("bottom", "Bottom", "tuck"),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w, h) = outer(p);
        let t = p.n("t");
        let tg = kit::tongue(p, h);
        if tg > h * 0.45 {
            return Err(format!("The tongue ({tg:.1} mm) is too long for a {h:.1} mm tall box."));
        }
        let hd = heads::head(self.shape).ok_or("unknown character")?;
        let sc = p.n("headSize") / 100.0;
        let shape = |i: usize, x0: f64, x1: f64| -> Option<Vec<P>> {
            (i == 2).then(|| {
                let mut v = vec![[x0, h]];
                v.extend(heads::place(&hd, x0, x1, 0.0, sc));
                v.push([x1, h]);
                geom::dedupe(v)
            })
        };
        let b: Body = kit::body(d, self.name, &[("Back", l), ("Side", w), ("Front", l), ("Side", w)], h, p.n("glue"), 90.0, 0.0, 0.0, &shape);
        kit::tuck(d, &b, 0.0, true, 0, &[1, 3], w, tg, t);
        kit::close(d, &b, 0.0, false, p.s("bottom"), tg, t);
        d.dim([b.x[2], h + w + tg + 6.0], [b.x1(2), h + w + tg + 6.0], "L", 0.0);
        d.dim([b.right() + 6.0, 0.0], [b.right() + 6.0, h], "H", 0.0);
        Ok(())
    }
}

macro_rules! charbox {
    ($c:ident, $id:literal, $name:literal, $shape:literal, $l:literal, $w:literal, $h:literal) => {
        pub static $c: CharBox = CharBox { id: $id, name: $name, shape: $shape, size: [$l, $w, $h] };
    };
}

charbox!(BUNNY, "bunny-box", "Bunny Treat Box", "bunny", 3.0, 3.0, 3.5);
charbox!(MOUSE, "mouse-box", "Mouse Treat Box", "mouse", 3.0, 3.0, 3.5);
charbox!(BEAR, "bear-box", "Bear Treat Box", "bear", 3.0, 3.0, 3.5);
charbox!(PANDA, "panda-box", "Panda Treat Box", "panda", 3.0, 3.0, 3.5);
charbox!(LION, "lion-box", "Lion Treat Box", "lion", 3.0, 3.0, 3.5);
charbox!(OWL, "owl-box", "Owl Treat Box", "owl", 3.0, 3.0, 3.5);
charbox!(UNICORN, "unicorn-box", "Unicorn Treat Box", "unicorn", 3.0, 3.0, 3.5);
charbox!(PIG, "pig-box", "Pig Treat Box", "pig", 3.0, 3.0, 3.5);
charbox!(CAT, "cat-box", "Cat Treat Box", "cat", 3.0, 3.0, 3.5);
charbox!(FOX, "fox-box", "Fox Treat Box", "fox", 3.0, 3.0, 3.5);
charbox!(SHEEP, "sheep-box", "Sheep Treat Box", "sheep", 3.0, 3.0, 3.5);
charbox!(BAT, "bat-box", "Bat Treat Box", "bat", 3.0, 3.0, 3.5);
charbox!(REINDEER, "reindeer-box", "Reindeer Treat Box", "reindeer", 3.0, 3.0, 3.5);
charbox!(DOG, "dog-box", "Dog Treat Box", "dog", 3.0, 3.0, 3.5);
charbox!(CHICK, "chick-box", "Chick Treat Box", "chick", 3.0, 3.0, 3.5);
charbox!(FROG, "frog-box", "Frog Treat Box", "frog", 3.0, 3.0, 3.5);
charbox!(PENGUIN, "penguin-box", "Penguin Treat Box", "penguin", 1.5, 1.5, 1.75);
charbox!(PENGUIN_WHOLE, "penguin-whole-box", "Whole Penguin Treat Box", "penguin-whole", 1.5, 1.5, 1.75);
charbox!(PENGUIN_HAT, "penguin-hat-box", "Santa Hat Penguin Treat Box", "penguin-hat", 1.5, 1.5, 1.75);
charbox!(POLAR_BEAR, "polar-bear-box", "Polar Bear Treat Box", "polar-bear", 1.5, 1.5, 1.75);
charbox!(POLAR_BEAR_HAT, "polar-bear-hat-box", "Knit Hat Polar Bear Treat Box", "polar-bear-hat", 1.5, 1.5, 1.75);
charbox!(POLAR_BEAR_PEEK, "polar-bear-peek-box", "Peeking Polar Bear Treat Box", "polar-bear-peek", 1.5, 1.5, 1.75);
charbox!(SANTA, "santa-box", "Santa Treat Box", "santa", 1.5, 1.5, 1.75);
charbox!(SANTA_FACE, "santa-face-box", "Santa Face Treat Box", "santa-face", 1.5, 1.5, 1.75);
charbox!(SANTA_SUIT, "santa-suit-box", "Santa Suit Treat Box", "santa-suit", 1.5, 1.5, 1.75);
charbox!(SNOWMAN, "snowman-box", "Snowman Treat Box", "snowman", 1.5, 1.5, 1.75);
charbox!(SNOWMAN_TIPPED, "snowman-tipped-box", "Tipped Hat Snowman Treat Box", "snowman-tipped", 1.5, 1.5, 1.75);
charbox!(SNOWMAN_WHOLE, "snowman-whole-box", "Whole Snowman Treat Box", "snowman-whole", 1.5, 1.5, 1.75);
charbox!(ELF, "elf-box", "Elf Treat Box", "elf", 1.5, 1.5, 1.75);
charbox!(ELF_WHOLE, "elf-whole-box", "Whole Elf Treat Box", "elf-whole", 1.5, 1.5, 1.75);
charbox!(ELF_EARS, "elf-ears-box", "Pointy Ear Elf Treat Box", "elf-ears", 1.5, 1.5, 1.75);

/* ───────── desk calendars ───────── */

#[derive(Clone, Copy, PartialEq)]
pub enum CalKind {
    /// one character's head card + plain month cards
    One(&'static str),
    /// every month card carries a different animal's head
    Twelve,
    /// month cards with a small animal index tab, stepping across
    Tabs,
}

pub struct DeskCal {
    pub id: &'static str,
    pub name: &'static str,
    pub kind: CalKind,
    pub size: [f64; 2],
}

impl Template for DeskCal {
    fn id(&self) -> &'static str {
        self.id
    }
    fn name(&self) -> &'static str {
        self.name
    }
    fn summary(&self) -> &'static str {
        "Tent desk calendar: stand with a card ledge, character on top, twelve month cards."
    }
    fn params(&self) -> Vec<ParamSpec> {
        let [l, w] = self.size;
        vec![
            params::len("L", "Width (L)", "Dimensions", l, 2.5, 9.0, "Width of the stand and the cards."),
            params::len("W", "Face height (W)", "Dimensions", w, 2.5, 9.0, "Height of the sloping front face."),
            params::len("base", "Base depth", "Dimensions", 0.0, 0.0, 4.0, "0 = automatic (half the face height)."),
            params::count("cards", "Month cards", "Cards", 12.0, 0.0, 12.0, "How many month cards to cut with the stand."),
            params::len("lip", "Card ledge", "Cards", 0.3, 0.15, 0.75, "Lip at the foot of the face the cards stand on."),
        ]
    }
    fn build(&self, p: &Params, d: &mut Draft) -> Result<(), String> {
        let (l, w) = (p.n("L"), p.n("W"));
        let t = p.n("t");
        let base = if p.n("base") > 0.0 { p.n("base") } else { w * 0.5 };
        if base >= w * 1.6 {
            return Err("The base is too deep for the face — the stand would lie flat.".into());
        }
        let lip = p.n("lip");
        let gt = (0.4 * IN).min(base * 0.6);
        // tent: lip · front · back · base · glue, stacked down the sheet
        let apex = 2.0 * (base / (2.0 * w)).asin().to_degrees();
        let (y1, y2, y3, y4) = (lip, lip + w, lip + 2.0 * w, lip + 2.0 * w + base);
        let back = d.piece("Stand", "Back", geom::rect(0.0, y2, l, w));
        let front = d.child("Front", geom::rect(0.0, y1, l, w), back, [0.0, y2], [l, y2], 180.0 - apex);
        d.child("Card ledge", geom::rect(0.0, 0.0, l, lip), front, [0.0, y1], [l, y1], -90.0);
        let b = d.child("Base", geom::rect(0.0, y3, l, base), back, [0.0, y3], [l, y3], 90.0 + apex / 2.0);
        let g = d.child("Glue tab", geom::rect(0.0, y4, l, gt), b, [0.0, y4], [l, y4], 90.0 + apex / 2.0);
        d.glue(g);
        let mut x = l + 10.0;
        // the character card for single-character calendars
        if let CalKind::One(shape) = self.kind {
            let hd = heads::head(shape).ok_or("unknown character")?;
            let neck = 0.5 * IN;
            let top = heads::height(&hd) * l;
            let y0 = top;
            let mut card = vec![[x, y0 + neck]];
            card.extend(heads::place(&hd, x, x + l, y0, 1.0));
            card.push([x + l, y0 + neck]);
            let c = d.piece("Head card", "Head", geom::dedupe(card));
            let tab = d.child("Glue tab", geom::rect(x, y0 + neck, l, neck), c, [x, y0 + neck], [x + l, y0 + neck], 180.0);
            d.glue(tab);
            x += l + 10.0;
        }
        // month cards, four to a row under the stand
        let n = p.n("cards") as usize;
        let (cw, ch) = (l - 2.0 * t - 2.0, w - lip - 0.15 * IN);
        let r = (cw * 0.04).min(3.0);
        let tab_h = 0.45 * IN;
        let extra = match self.kind {
            CalKind::Twelve => cw * 0.55,
            CalKind::Tabs => tab_h,
            CalKind::One(_) => 0.0,
        };
        let top0 = y4 + gt + 10.0;
        for i in 0..n {
            let (cx, cy) = ((i % 4) as f64 * (cw + 6.0), top0 + (i / 4) as f64 * (ch + extra + 6.0) + extra);
            let name = format!("Month {}", i + 1);
            let poly = match self.kind {
                CalKind::One(_) => geom::rounded_rect(cx, cy, cw, ch, r),
                CalKind::Twelve => {
                    let shape = heads::ANIMALS[i % heads::ANIMALS.len()];
                    let hd = heads::head(shape).ok_or("unknown character")?;
                    let k = extra / (heads::height(&hd) * cw);
                    let mut v = vec![[cx, cy + ch]];
                    v.extend(heads::place(&hd, cx, cx + cw, cy, k.min(1.0)));
                    v.push([cx + cw, cy + ch]);
                    geom::dedupe(v)
                }
                CalKind::Tabs => {
                    // a rounded index tab, stepping across the twelve cards
                    let tw = cw / 4.0;
                    let tx = cx + (i % 4) as f64 * (cw - tw) / 3.0;
                    let mut v = vec![[cx, cy + ch], [cx, cy], [tx, cy]];
                    v.extend(geom::arc([tx + tab_h * 0.5, cy - tab_h * 0.5], tab_h * 0.5, 180.0, 270.0));
                    v.extend(geom::arc([tx + tw - tab_h * 0.5, cy - tab_h * 0.5], tab_h * 0.5, 270.0, 360.0));
                    v.extend([[tx + tw, cy], [cx + cw, cy], [cx + cw, cy + ch]]);
                    geom::dedupe(v)
                }
            };
            d.piece(&name, &name, poly);
        }
        d.dim([0.0, -6.0], [l, -6.0], "L", 0.0);
        d.dim([-6.0, y1], [-6.0, y2], "W", 0.0);
        let _ = x;
        Ok(())
    }
}

macro_rules! deskcal {
    ($c:ident, $id:literal, $name:literal, $kind:expr, $l:literal, $w:literal) => {
        pub static $c: DeskCal = DeskCal { id: $id, name: $name, kind: $kind, size: [$l, $w] };
    };
}

deskcal!(CAL_CAT, "cat-desk-calendar", "Cat Desk Calendar 2027", CalKind::One("cat"), 4.0, 5.0);
deskcal!(CAL_DOG, "dog-desk-calendar", "Dog Desk Calendar 2027", CalKind::One("dog"), 4.0, 5.0);
deskcal!(CAL_BUNNY, "bunny-desk-calendar", "Bunny Desk Calendar 2027", CalKind::One("bunny"), 4.0, 5.0);
deskcal!(CAL_BEAR, "bear-desk-calendar", "Bear Desk Calendar 2027", CalKind::One("bear"), 4.0, 5.0);
deskcal!(CAL_PANDA, "panda-desk-calendar", "Panda Desk Calendar 2027", CalKind::One("panda"), 4.0, 5.0);
deskcal!(CAL_FOX, "fox-desk-calendar", "Fox Desk Calendar 2027", CalKind::One("fox"), 4.0, 5.0);
deskcal!(CAL_PIG, "pig-desk-calendar", "Pig Desk Calendar 2027", CalKind::One("pig"), 4.0, 5.0);
deskcal!(CAL_MOUSE, "mouse-desk-calendar", "Mouse Desk Calendar 2027", CalKind::One("mouse"), 4.0, 5.0);
deskcal!(CAL_LION, "lion-desk-calendar", "Lion Desk Calendar 2027", CalKind::One("lion"), 4.0, 5.0);
deskcal!(CAL_SHEEP, "sheep-desk-calendar", "Sheep Desk Calendar 2027", CalKind::One("sheep"), 4.0, 5.0);
deskcal!(CAL_FROG, "frog-desk-calendar", "Frog Desk Calendar 2027", CalKind::One("frog"), 4.0, 5.0);
deskcal!(CAL_OWL, "owl-desk-calendar", "Owl Desk Calendar 2027", CalKind::One("owl"), 4.0, 5.0);
deskcal!(CAL_CHICK, "chick-desk-calendar", "Chick Desk Calendar 2027", CalKind::One("chick"), 4.0, 5.0);
deskcal!(CAL_UNICORN, "unicorn-desk-calendar", "Unicorn Desk Calendar 2027", CalKind::One("unicorn"), 4.0, 5.0);
deskcal!(CAL_TWELVE, "twelve-animal-desk-calendar", "Twelve Animals Desk Calendar 2027", CalKind::Twelve, 4.0, 5.0);
deskcal!(CAL_TABS, "animal-tab-calendar", "Animal Tab Desk Calendar 2027", CalKind::Tabs, 3.75, 3.85);

#[cfg(test)]
mod tests {
    use crate::model::Kind;
    use crate::params::Values;

    #[test]
    fn head_sits_on_the_front_panel_only() {
        let d = crate::generate("bunny-box", &Values::new()).unwrap().dieline;
        let front = d.panels.iter().find(|p| p.name == "Front").unwrap();
        let fb = crate::geom::bbox(front.poly.iter().copied()).unwrap();
        // the ears rise more than the panel width above the body's top crease
        let side = d.panels.iter().find(|p| p.name == "Side").unwrap();
        let top = crate::geom::bbox(side.poly.iter().copied()).unwrap()[1];
        assert!(top - fb[1] > (fb[2] - fb[0]) * 0.95, "head {} body {}", fb[1], top);
        assert_eq!(d.lines_of(Kind::Cut).filter(|l| l.closed).count(), 1);
    }

    #[test]
    fn desk_calendar_cuts_twelve_cards() {
        let d = crate::generate("cat-desk-calendar", &Values::new()).unwrap().dieline;
        assert_eq!(d.pieces.len(), 1 + 1 + 12);
        let d = crate::generate("twelve-animal-desk-calendar", &Values::new()).unwrap().dieline;
        assert_eq!(d.pieces.len(), 1 + 12);
    }
}
