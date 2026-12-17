use av1_grain::parse_grain_table;
use std::{fs, path::Path};

fn check(root: &Path, name: &str, expected: &[(u64,u64,u16)], scaled: bool) {
    let text = fs::read_to_string(root.join(name)).expect("read exported table");
    let segments = parse_grain_table(&text).expect("parse exported table");
    assert_eq!(segments.len(),expected.len(),"segment count: {name}");
    for (s,e) in segments.iter().zip(expected) {
        assert_eq!((s.start_time,s.end_time,s.random_seed),*e,"interval or seed: {name}");
        assert_eq!(s.scaling_points_y.as_slice(),if scaled { &[[0,6],[255,128]] } else { &[[0,11],[255,255]] });
        assert_eq!(s.ar_coeff_lag,0);
        assert_eq!(s.scaling_shift,8);
    }
    println!("PASS consumer {name}: {} active segments",segments.len());
}

fn main() {
    let root=std::env::args_os().nth(1).expect("fixture directory");
    let root=Path::new(&root);
    check(root,"consumer.tbl",&[(0,10,11),(20,30,12)],true);
    check(root,"consumer-loop.tbl",&[(0,10,11),(20,30,12),(30,40,11),(50,60,12),(60,65,11)],false);
    check(root,"consumer-static.tbl",&[(0,u64::MAX,1)],false);
    for depth in [8,10] {
        let read=|name: String| parse_grain_table(&fs::read_to_string(root.join(name)).expect("read archived table")).expect("parse archived");
        let actual=read(format!("archived-{depth}.tbl"));
        let mapped=read(format!("archived-map-{depth}.tbl"));
        assert_eq!(actual.len(),48,"archived active event count");
        assert_eq!(mapped.len(),3,"mapped active event count");
        assert_eq!(mapped[0].start_time,166778);
        assert_eq!(mapped[2].end_time,1416667);
        assert_eq!(mapped[0].random_seed,actual[0].random_seed);
        assert_eq!(mapped[1].random_seed,actual[0].random_seed);
        assert_eq!(mapped[2].random_seed,actual[47].random_seed);
        println!("PASS archived consumer {depth}-bit: {} source / {} mapped active events",actual.len(),mapped.len());
    }
}
