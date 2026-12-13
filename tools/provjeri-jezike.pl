use strict; use warnings;
use Encode qw(decode encode);
binmode(STDOUT, ":utf8");

# Checks the .lang files against the texts the program uses.
#
#   perl tools/provjeri-jezike.pl                 check every jezici/*.lang
#   perl tools/provjeri-jezike.pl --keys          print every key (Croatian text), one per line
#
# The keys are the string literals in L.T("...") and L.F("...") in src/*.cs. Reported:
# a key missing from a file, a key in a file that the program no longer uses, a key that
# contains = (it would split wrongly), and a translation whose {0} {1}... differ from the key.
# Exit code 1 when anything is wrong, so gradi.sh stops.

my $root = $0; $root =~ s{[\\/][^\\/]*[\\/][^\\/]*$}{}; $root = '.' if $root eq $0;

my %keys; my @order;
for my $f (glob("$root/src/*.cs")) {
    open(my $h, '<:raw', $f) or die "$f: $!\n";
    my $src = decode('UTF-8', do { local $/; <$h> }); close $h;
    while ($src =~ /\bL\.[TF]\(\s*"((?:[^"\\]|\\.)*)"/g) {
        my $k = $1;
        $k =~ s/\\(["\\])/$1/g;
        next if $k eq '';
        push @order, $k unless $keys{$k}++;
    }
}

if (@ARGV && $ARGV[0] eq '--keys') { print "$_\n" for @order; exit 0; }

my $bad = 0;
for my $k (@order) { if ($k =~ /=/) { print "key contains '=': $k\n"; $bad++; } }

sub ph { my $s = shift; join ',', sort ($s =~ /\{(\d+)\}/g) }

for my $f (glob("$root/jezici/*.lang")) {
    open(my $h, '<:raw', $f) or die "$f: $!\n";
    my $text = decode('UTF-8', do { local $/; <$h> }); close $h;
    $text =~ s/^\x{FEFF}//;
    my %have; my $culture = 0;
    for my $l (split /\r?\n/, $text) {
        $culture = 1 if $l =~ /^#culture=\S/;
        next if $l =~ /^\s*$/ || $l =~ /^#/;
        my $j = index($l, '=');
        if ($j <= 0) { print "$f: line without '=': $l\n"; $bad++; next; }
        my ($k, $v) = (substr($l, 0, $j), substr($l, $j + 1));
        $k =~ s/^\s+|\s+$//g; $v =~ s/^\s+|\s+$//g;
        if (exists $have{$k}) { print "$f: twice: $k\n"; $bad++; }
        $have{$k} = $v;
        if (!$keys{$k}) { print "$f: not used by the program: $k\n"; $bad++; }
        elsif ($v eq '') { print "$f: empty translation: $k\n"; $bad++; }
        elsif (ph($k) ne ph($v)) { print "$f: placeholders differ: $k\n"; $bad++; }
    }
    print "$f: no #culture= line\n", $bad++ unless $culture;
    for my $k (@order) { if (!exists $have{$k}) { print "$f: missing: $k\n"; $bad++; } }
}
print $bad ? "$bad problem(s)\n" : "jezici: OK, " . scalar(@order) . " keys\n";
exit($bad ? 1 : 0);
