//! Length units. Internal storage is millimetres; PDF points are derived (1 pt = 1/72 in).

use serde::{Deserialize, Serialize};
use thiserror::Error;

const MM_PER_INCH: f64 = 25.4;

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum Unit {
    Mm,
    Cm,
    Inch,
    Point,
}

#[derive(Debug, Error, PartialEq)]
pub enum UnitError {
    #[error("empty value")]
    Empty,
    #[error("not a number: {0}")]
    NotANumber(String),
    #[error("value is not finite")]
    NotFinite,
}

/// A length stored in millimetres.
#[derive(Debug, Clone, Copy, PartialEq, PartialOrd, Serialize, Deserialize)]
pub struct Length(f64);

impl Length {
    pub fn from_mm(v: f64) -> Self {
        Self(v)
    }

    pub fn new(value: f64, unit: Unit) -> Self {
        Self(match unit {
            Unit::Mm => value,
            Unit::Cm => value * 10.0,
            Unit::Inch => value * MM_PER_INCH,
            Unit::Point => value * MM_PER_INCH / 72.0,
        })
    }

    pub fn mm(self) -> f64 {
        self.0
    }

    pub fn to(self, unit: Unit) -> f64 {
        match unit {
            Unit::Mm => self.0,
            Unit::Cm => self.0 / 10.0,
            Unit::Inch => self.0 / MM_PER_INCH,
            Unit::Point => self.0 / MM_PER_INCH * 72.0,
        }
    }

    /// Parse user text such as `10`, `10.5mm`, `2 cm`, `1in`, `72pt`.
    /// A bare number uses `default_unit`.
    pub fn parse(text: &str, default_unit: Unit) -> Result<Self, UnitError> {
        let t = text.trim().to_ascii_lowercase();
        if t.is_empty() {
            return Err(UnitError::Empty);
        }
        let (num, unit) = if let Some(n) = t.strip_suffix("mm") {
            (n, Unit::Mm)
        } else if let Some(n) = t.strip_suffix("cm") {
            (n, Unit::Cm)
        } else if let Some(n) = t.strip_suffix("in") {
            (n, Unit::Inch)
        } else if let Some(n) = t.strip_suffix("pt") {
            (n, Unit::Point)
        } else {
            (t.as_str(), default_unit)
        };
        let value: f64 = num
            .trim()
            .parse()
            .map_err(|_| UnitError::NotANumber(text.trim().to_string()))?;
        if !value.is_finite() {
            return Err(UnitError::NotFinite);
        }
        Ok(Self::new(value, unit))
    }
}

#[cfg(test)]
#[allow(clippy::unwrap_used)]
mod tests {
    use super::*;

    #[test]
    fn converts_between_units() {
        assert!((Length::new(1.0, Unit::Inch).mm() - 25.4).abs() < 1e-9);
        assert!((Length::new(72.0, Unit::Point).to(Unit::Inch) - 1.0).abs() < 1e-9);
        assert!((Length::new(2.0, Unit::Cm).mm() - 20.0).abs() < 1e-9);
    }

    #[test]
    fn parses_suffixes_and_default() {
        assert_eq!(Length::parse("10", Unit::Mm), Ok(Length::from_mm(10.0)));
        assert_eq!(Length::parse(" 2 cm ", Unit::Mm), Ok(Length::from_mm(20.0)));
        assert!((Length::parse("1in", Unit::Mm).unwrap().mm() - 25.4).abs() < 1e-9);
        assert_eq!(Length::parse("", Unit::Mm), Err(UnitError::Empty));
        assert!(matches!(
            Length::parse("abc", Unit::Mm),
            Err(UnitError::NotANumber(_))
        ));
        assert_eq!(Length::parse("inf", Unit::Mm), Err(UnitError::NotFinite));
    }
}
