/// Every pet shares one 32 x 23 canvas and the same outline, so the window, the three
/// count circles and dragging work the same for all of them.
extension PetSkin {
    static let all: [PetSkin] = [
        PetSkin("cream", "奶油猫", ["o": 0xF6F1E3, "p": 0xF6B6D1], """
                ####            ####
                ####            ####
                ######        ######
                ######        ######
                ##oo############oo##
              ####oo############oo####
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooooooooooooooooooo##
            ####oooo##oooooooo##oooo####
            ##oooooo##oooooooo##oooooo##
            ##oooooo##oooooooo##oooooo##
            ##oooooo##oooooooo##oooooo##  ##
            ##oopppooooo#oo#ooooopppoo##  ##
            ##oooooooooo####oooooooooo##  ##
            ##oooooooooooooooooooooooo## ###
            ####oooooooooooooooooooo#### ###
              ####oooooooooooooooo#########
              ####oooooooooooooooo####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("tabby", "橘猫", ["o": 0xF9B45C, "s": 0xDE7F2E, "w": 0xFFF3DF, "p": 0xFF8E86], """
                ####            ####
                ####            ####     ##
                ######        ######    #oo#
                ######        ######    #ss#
                ##oo############oo##    #oo#
              ####oo############oo####  #ss#
              ####oooossossossoooo####  #oo#
              ##oooooossossossoooooo##  #ss#
              ##ooooooooossooooooooo##  #oo#
            ####oooo##oooooooo##oooo####ooo#
            ##sssooo##oooooooo##ooosss##oo##
            ##oooooo##oooooooo##oooooo#####
            ##ssoooo##owwwwwwo##ooooss###
            ##oopppoooww#ww#wwooopppoo##
            ##ooooooooww####wwoooooooo##
            ##sssooooooowwwwooooooosss##
            ####oooooooooooooooooooo####
              ####oooooooooooooooo####
              ####oooooooooooooooo####
                ##ww############ww##
                ##ww############ww##
                ######        ######
                ######        ######
            """),
        PetSkin("black", "黑猫", ["o": 0x4B4A57, "y": 0xFFD84F, "m": 0xF6F1E3, "p": 0xE98FAA, "r": 0xE8453C, "b": 0xFFC83D], eyes: .init(column: 7, width: 3, lid: "y"), """
                ####            ####
                ####            ####
                ######        ######
                ######        ######
                ##oo############oo##
              ####oo############oo####
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooooooooooooooooooo##  ###
            ####oooyyyooooooooyyyooo####  ##
            ##oooooy#yooooooooy#yooooo##  ##
            ##oooooy#yooooooooy#yooooo## ###
            ##oooooyyyooooooooyyyooooo#####
            ##oopppooooomoomooooopppoo####
            ##oooooooooommmmoooooooooo####
            ##oooooooooooooooooooooooo####
            ####oooooooooooooooooooo######
              ####rrrrrrrbbrrrrrrr#######
              ####ooooooobbooooooo####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("calico", "三花猫", ["o": 0xFFF9EE, "a": 0xF4A24A, "b": 0x5B4A47, "p": 0xF9B0C4], """
                ####            ####
                ####            ####
                ######        ######
                ######        ######
                ##aa############bb##
              ####aa############bb####
              ####aaaaaaoooobbbbbb####
              ##aaaaaaaaooooobbbbbbb##
              ##aaaaaaaooooooobbbbbb##
            ####aaaa##aaoooooo##bbbb####
            ##aaaaaa##aooooooo##oobbbb##
            ##aaaaao##oooooooo##oooobb##
            ##aaaooo##oooooooo##oooooo##  ##
            ##oopppooooo#oo#ooooopppoo##  ##
            ##oooooooooo####oooooooooo##  ##
            ##oooooooooooooooooooaaaaa## ###
            ####oooooooooooooooaaaaa#### ###
              ####ooooooooooooaaaa#########
              ####ooooooooooooaaaa####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("shiba", "柴犬", ["o": 0xEDA557, "w": 0xFFF6E8, "e": 0xF7C9B0, "p": 0xFF9C8F], """
                ##                ##
                ####            ####
                #ee###        ###ee#
                #eeo##        ##oee#   ####
                #eoo############ooe#  #oooo#
              ###ooo############ooo####ow#o#
              ####oooooooooooooooo#####owwo#
              ##oooowwoooooooowwoooo####ooo#
              ##oooooooooooooooooooo###ooo#
            ####oooo##oooooooo##oooo####oo#
            ##oooooo##oooooooo##oooooo####
            ##wwoooo##oowwwwoo##ooooww##
            ##wwwwww##ww####ww##wwwwww##
            ##wwpppwwwwww##wwwwwwpppww##
            ##wwwwwwwww#w##w#wwwwwwwww##
            ##wwwwwwwwww#ww#wwwwwwwwww##
            ####wwwwwwwwwwwwwwwwwwww####
              ####wwwwwwwwwwwwwwww####
              ####oowwwwwwwwwwwwoo####
                ##ww############ww##
                ##ww############ww##
                ######        ######
                ######        ######
            """),
        PetSkin("puppy", "垂耳小狗", ["w": 0xFFF8EA, "a": 0xC98A54, "d": 0x9A6238, "p": 0xFFB3B8], eyes: .init(column: 10), """



                  ################
                ####################
              ####aaaaaawwwwaaaaaa####
              ##aaaaaaaawwwwaaaaaaaa##
            ####ddaaaaaawwwwaaaaaadd####
            ##dddd##aaaawwwwaaaa##dddd##
            ##dddd##aa##aaaa##aa##dddd##
            ##dddd##ww##wwww##ww##dddd##
            ##dddd##ww##wwww##ww##dddd## ###
            ##dddd##ww##wwww##ww##dddd###ww#
            ##dddd##wwww####wwww##dddd###ww#
            ######pppwwww##wwwwppp#######aa#
                ##wwwww#w##w#wwwww#####aaa#
                ##wwwwww#ww#wwwwww##aaaaa#
                ##wwwwwwwwwwwwwwww##aaaa#
                ##wwwwwwwwwwwwwwww######
                ##ww############ww##
                ##ww############ww##
                ######        ######
                ######        ######
            """),
        PetSkin("bunny", "兔子", ["o": 0xFFFFFF, "e": 0xFBB9CE, "p": 0xFBA9C4], eyes: .init(row: 11), """
                 ####          ####
                ######        ######
                ##ee##        ##ee##
                ##ee##        ##ee##
                ##ee##        ##ee##
                ##ee##        ##ee##
                ##ee##        ##ee##
                ##ee############ee##
              ####oo############oo####
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
            ####oooo##oooooooo##oooo####
            ##oooooo##oooooooo##oooooo##
            ##oooooo##oooooooo##oooooo####
            ##oooooo##oooooooo##oooooo##oo#
            ##oopppooooo#oo#ooooopppoo##ooo#
            ##oooooooooo####oooooooooo##ooo#
            ####oooooooooooooooooooo###ooo#
              ####oooooooooooooooo########
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("fox", "狐狸", ["o": 0xF58A3C, "w": 0xFFF6E8, "e": 0x5A3A33, "k": 0x5A3A33, "p": 0xFFA08F], eyes: .init(column: 6, right: 16), """
              ####            ####
              ####            ####
              ##ee##        ##ee##
              ##ee##        ##ee##    ####
              ##ee############ee##    ####
              ##oo############oo##  ##wwww##
            ####oooooooooooooooo######wwww##
            ##oooooooooooooooooooo##wwwwww##
            ##oooooooooooooooooooo##wwwwww##
            ##oooo##oooooooo##oooo##wowwow##
            ##oooo##oooooooo##oooo##oooooo##
            ##wooo##ooowwooo##ooow##oooooo##
            ##wwww##ww####ww##wwww##oooooo##
            ##wpppwwwww##wwwwwpppw##oooooo##
            ##wwwwwww#w##w#wwwwwww##oooooo##
            ####wwwwww#ww#wwwwww####oooo####
              ####wwwwwwwwwwww####oooooo##
              ####owwwwwwwwwwo####oooo####
              ####owwwwwwwwwwo####oooo##
              ##oo############oo######
              ##kk############kk##
              ######        ######
              ######        ######
            """),
        PetSkin("panda", "熊猫", ["o": 0xFFFFFF, "w": 0xFFFFFF, "g": 0x7CC46A, "d": 0x4F9A4A, "p": 0xFBB2C6], eyes: .init(row: 10, height: 2, lid: "w"), """

              ######            ######
              ########        ######## ####
              ########        #########ddd#
              ######################## ##d##
              ########################  #gg#
              ####oooooooooooooooo####  #gg#
              ##oooooooooooooooooooo##  #gg#
              ##ooo####oooooo####ooo##  #dd#
            ####oo#####oooooo#####oo#####gg#
            ##oooo##ww#oooooo#ww##oooo###gg#
            ##oooo##ww#oooooo#ww##oooo###gg#
            ##oooo####oo####oo####oooo###dd#
            ##oppp###oooo##oooo###pppo###gg#
            ##ooooooooo#o##o#ooooooooo###gg#
            ##oooooooooo#oo#oooooooooo###gg#
            ####oooooooooooooooooooo#####dd#
              ######oooooooooooo######  #gg#
              ######oooooooooooo######  #gg#
                ####################    #gg#
                ####################    #dd#
                ######        ######    #gg#
                ######        ######    ####
            """),
        PetSkin("bear", "小熊", ["o": 0xC08552, "e": 0xF0C79B, "w": 0xF7DDB9, "p": 0xF08D7E, "r": 0xE8453C, "k": 0xBE2F2B], """

               ######          ######
              ##oooo##        ##oooo##
              ##oeeo##        ##oeeo##
              ##oeeo############oeeo##
              ##oooo############oooo##
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooooooooooooooooooo##
            ####oooo##oooooooo##oooo####
            ##oooooo##oooooooo##oooooo##
            ##oooooo##ow####wo##oooooo##
            ##oooooo##ww####ww##oooooo##
            ##oopppoowwww##wwwwoopppoo##
            ##oooooooww#w##w#wwooooooo##
            ##ooooooowww#ww#wwwooooooo##
            ####oooooowwwwwwwwoooooo####
              ####rrrrrrrrrrrrrrrr####
              ####rrrrrrrrrrrrrrrr####
                ##oo########rrrroo##
                ##oo#########rrroo##
                ######       kkk####
                ######        ######
            """),
        PetSkin("koala", "考拉", ["o": 0xAEB6C4, "e": 0xF3D9E0, "n": 0x3F434F, "w": 0xEEF1F6, "p": 0xF7A8BC], """

              ####                ####
            ########            ########
            ##oooo####        ####oooo##
            ##oeeoo##############ooeeo##
            ##eeeeoo############ooeeee##
            ##eeeeooooooooooooooooeeee##
            ##oeeooooooooooooooooooeeo##
            ####oooooooooooooooooooo####
              ##oooo##oooooooo##oooo##
              ##oooo##oonnnnoo##oooo##
              ##oooo##oonnnnoo##oooo##
              ##oooo##oonnnnoo##oooo##
              ##opppooonnnnnnooopppo##
              ##oooooooooooooooooooo##
              ##ooooooooo##ooooooooo##
              ####oooooooooooooooo####
                ##oowwwwwwwwwwwwoo##
                ##oowwwwwwwwwwwwoo##
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("hamster", "仓鼠", ["o": 0xF6B765, "w": 0xFFF8EC, "e": 0xF9A9A8, "k": 0xF9A9A8, "t": 0xEADBB9, "p": 0xFF9F9B, "n": 0xF0808A], bend: 14, """


                #####          #####
                #ee##          ##ee#
               ##ee##############ee##
              ####oo############oo####
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooooooooooooooooooo##
            ####oooo##ooowwooo##oooo####
            ##oooooo##oowwwwoo##oooooo##
            ##ooowww##wwwwwwww##wwwooo##
            ##owwwww##wwwnnwww##wwwwwo##
            ##wwpppwwwwww##wwwwwwpppww##
            ##wwwwwwwwwwwwwwwwwwwwwwww##
            ##wwwwwwwwww####wwwwwwwwww##
            ##wwwwwwwkk#tttt#kkwwwwwww##
            ####wwwwwkk#tttt#kkwwwww####
              ####wwwwww####wwwwww####
              ####wwwwwwwwwwwwwwww####
                ####################
                #kkkk#        #kkkk#
                ######        ######
            """),
        PetSkin("pig", "小猪", ["o": 0xFDC6D3, "d": 0xF28FAA, "p": 0xF9879F], eyes: .init(row: 8), """


                ####            ####
                ######        ######
                ##dd############dd##
              ####dd############dd####
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooo##oooooooo##oooo##
            ####oooo##oooooooo##oooo####
            ##oooooo##oooooooo##oooooo## ###
            ##oooooo##oooooooo##oooooo## # #
            ##ooooooooddddddddoooooooo## ###
            ##oopppooodd#dd#ddooopppoo####
            ##oooooooodd#dd#ddoooooooo###
            ##ooooooooddddddddoooooooo##
            ####oooooooooooooooooooo####
              ####oooooooooooooooo####
              ####oooooooooooooooo####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("cow", "奶牛", ["o": 0xFFFFFF, "b": 0x45403D, "h": 0xF2D49B, "e": 0xF9B7C6, "m": 0xFBC3CF, "p": 0xF99BB0], eyes: .init(row: 8), """

                   ###        ###
                   #h##      ##h#
              ###  #hh#      #hh#  ###
             ##e####################e##
             ##ee##################ee##
              ####ooooooooobbbbbbb####
              ##oooooooooooobbbbbbbb##
              ##oooo##oooooooo##bbbb##
            ####oooo##oooooooo##bbbb####
            ##bbbooo##oooooooo##bbbbbb##
            ##bbbooo##oooooooo##oobbbb##  ##
            ##ooooooommmmmmmmmmoooobbb##  ##
            ##opppoommm#mmmm#mmmoopppo## ###
            ##oooooommm#mmmm#mmmoooooo##  #
            ##bbbboommmmmmmmmmmmoooooo##  #
            ####bbbbommmmmmmmmmooooo#### ##
              ####bbbboooooooooooo########
              ####bbbooooooooooooo####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("sheep", "绵羊", ["o": 0xFFFBF0, "s": 0xF6D3B0, "d": 0x5B4A47, "e": 0xDDA67C, "p": 0xF99BA0], bend: 21, """

                   ###  ####  ###
                 ##################
                ###ooo##oooo##ooo###
               ##oooooooooooooooooo##
              ###oooooooooooooooooo###
              ##oooooooooooooooooooo##
             ###oooossssssssssssoooo###
             ##eeesssssssssssssssseee##
            ###oeess##ssssssss##sseeo###
            ##ooooss##ssssssss##ssoooo##
            ##ooooss##ssssssss##ssoooo##
            ###oooss##ssssssss##ssooo###
             ##oospppsss#ss#ssspppsoo##
            ###oosssssss####sssssssoo###
            ##oooossssssssssssssssoooo##
            ##ooooossssssssssssssooooo##
            ###oooooooooooooooooooooo###
             ###oooooooooooooooooooo###
              ####oo############oo####
                ##dd##        ##dd##
                ##dd##        ##dd##
                ######        ######
            """),
        PetSkin("capybara", "水豚", ["o": 0xC99A68, "d": 0xA8764B, "e": 0x8A5F3D, "y": 0xFFA63D, "g": 0x6DB65B, "p": 0xF08D7E], eyes: nil, """



                       ##ggg#
                      ##yyyy##
                      #yyyyyy#
                      #yyyyyy#
               ####   #yyyyyy#   ####
              ##ee################ee##
              ##oo################oo##
              ##oooooooooooooooooooo##
            ####oooooooooooooooooooo####
            ##oooo####oooooooo####oooo##
            ##oooooooddddddddddooooooo##
            ##opppoood#dddddd#dooopppo##
            ##oooooooddddddddddooooooo##
            ##ooooooodddd##ddddooooooo##
            ##oooooooooddddddooooooooo##
            ####oooooooooooooooooooo####
              ####oo############oo####
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("chick", "小鸡", ["o": 0xFFDD59, "w": 0xF9BF3B, "b": 0xF68B2C, "p": 0xFF9A7D], eyes: .init(row: 10), bend: 17, """


                       ## ##
                      #oo##o#
                    ####oooo####
                  ######oooo######
                ####oooooooooooo####
                ##oooooooooooooooo##
              ####oooooooooooooooo####
              ##oooooooooooooooooooo##
              ##oooo##oooooooo##oooo##
              ##oooo##oooooooo##oooo##
            ####oooo##oooooooo##oooo####
            ##wwoooo##oobbbboo##ooooww##
            ##wwopppooobbbbbbooopppoww##
            ##wwwooooooobbbbooooooowww##
            ####woooooooooooooooooow####
              ##oooooooooooooooooooo##
              ####oooooooooooooooo####
                ####oooooooooooo####
                  ################
                   #bb#      #bb#
                  ######    ######
            """),
        PetSkin("penguin", "企鹅", ["n": 0x4A5F8F, "w": 0xFFFFFF, "b": 0xFFA531, "p": 0xFBA9BE], bend: 15, """


                    ############
                  ################
                ####nnnnnnnnnnnn####
                ##nnnnnnnnnnnnnnnn##
              ####nnnnnnnnnnnnnnnn####
              ##nnnwwwwnnnnnnwwwwnnn##
              ##nnwwwwwwnwwnwwwwwwnn##
              ##nnww##wwwwwwww##wwnn##
              ##nnww##wwwwwwww##wwnn##
            ####nnww##wwwwwwww##wwnn####
            ##nnnnww##wwbbbbww##wwnnnn##
            ##nnnwpppwwwbbbbwwwpppwnnn##
            ##nnnnwwwwwwwwwwwwwwwwnnnn##
            ##nnnnwwwwwwwwwwwwwwwwnnnn##
            ######wwwwwwwwwwwwwwww######
              ##nnwwwwwwwwwwwwwwwwnn##
              ####nwwwwwwwwwwwwwwn####
                ####wwwwwwwwwwww####
                  ################
                 #bbbb#      #bbbb#
                 ######      ######
            """),
        PetSkin("frog", "青蛙", ["o": 0x93D266, "w": 0xFFFFFF, "l": 0xDDF2B8, "p": 0xFF9E9E], eyes: .init(column: 4, row: 4, width: 6, height: 5, fill: "o"), bend: 19, """


                ######        ######
               ##oooo##      ##oooo##
              ##owwwwo##    ##owwwwo##
              ##ww##ww########ww##ww##
              ##ww##ww########ww##ww##
              ##ww##wwooooooooww##ww##
              ##owwwwoooooooooowwwwo##
            ####oooooooooooooooooooo####
            ##oooooooooooooooooooooooo##
            ##oooooooooooooooooooooooo##
            ##oooo#oooooooooooooo#oooo##
            ##opppo##############opppo##
            ##oooooooooooooooooooooooo##
            ##oooolllllllllllllllloooo##
            ####ooollllllllllllllooo####
              ####oolllllllllllloo####
              ####oolllllllllllloo####
                ##oo############oo##
              ####oo############oo####
              ########        ########
              ########        ########
            """),
        PetSkin("dino", "小恐龙", ["o": 0x86D3B0, "k": 0xFFB648, "l": 0xF6F3C9, "w": 0xFFFFFF, "p": 0xFF9E9E], """


                 ##     ####     ##
                #kk#   #kkkk#   #kk#
                #kkk# #kkkkkk# #kkk#
              ########################
              ####oooooooooooooooo####   ##
              ##oooooooooooooooooooo##  #oo#
              ##oooooooooooooooooooo##  #oo#
            ####oooo##oooooooo##oooo#####oo#
            ##oooooo##oooooooo##oooooo###oo#
            ##oooooo##oooooooo##oooooo###oo#
            ##oooooo##oooooooo##oooooo###oo#
            ##oopppooo#oooooo#ooopppoo##ooo#
            ##oooooooo########ooooooooooooo#
            ##ooooooooowoooowoooooooooooooo#
            ####oooolllllllllllloooooooooo##
              ####ollllllllllllllo##ooooo##
              ####ollllllllllllllo#######
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("octopus", "章鱼", ["o": 0xC9A2F2, "l": 0xE6D2FB, "d": 0xA77BDD, "p": 0xFF97BC], bend: 15, """


                    ############
                  ################
                ####oooooooooooo####
                ##oolloooooooooooo##
              ####ollloooooooooooo####
              ##oolloooooooooooooooo##
              ##oooooooooooooooooooo##
              ##oooo##oooooooo##oooo##
              ##oooo##oooooooo##oooo##
              ##oooo##oooooooo##oooo##
              ##oooo##oo####oo##oooo##
              ##opppoooo#dd#oooopppo##
              ##oooooooo####oooooooo##
              ##oooooooooooooooooooo##
            ####oooooooooooooooooooo####
            ##oooooooooooooooooooooooo##
            ##oooo##ooooo##ooooo##oooo##
            ##ooo####ooo####ooo####ooo##
            ##oo#  #ooo#    #ooo#  #oo##
            ##ll#  #lll#    #lll#  #ll##
             ###    ###      ###    ###
            """),
        PetSkin("ghost", "小幽灵", ["w": 0xF3F6FF, "d": 0xD3DBF5, "p": 0xFFB0CB], eyes: .init(row: 8), bend: 15, """

                    ############
                  ################
                ####wwwwwwwwwwww####
                ##wwwwwwwwwwwwwwww##
              ####wwwwwwwwwwwwwwww####
              ##wwwwwwwwwwwwwwwwwwww##
              ##wwwwwwwwwwwwwwwwwwww##
              ##wwww##wwwwwwww##wwww##
              ##wwww##wwwwwwww##wwww##
              ##wwww##wwwwwwww##wwww##
            ####wwww##ww####ww##wwww####
            ##wwwpppwwww####wwwwpppwww##
            ##wwwwwwwwwwwwwwwwwwwwwwww##
            ####wwwwwwwwwwwwwwwwwwww####
              ##wwwwwwwwwwwwwwwwwwww##
              ##wwwwwwwwwwwwwwwwwwww##
              ##wwwwdwwwwwwwwwwdwwww##
              ##dww###wwddddww###wwd##
               ####  ##########  ####



            """),
        PetSkin("unicorn", "独角兽", ["o": 0xFFFFFF, "y": 0xFFD24A, "Y": 0xF2A93B, "e": 0xFBC1D6, "a": 0xFF9CC4, "b": 0xB79CF5, "c": 0x86CDF9, "p": 0xFFB0CB], eyes: .init(row: 10), """


                         ##
                        #yy#
                ####    #YY#    ####
                ##ee##  #yy#  ##ee##
                ##ee#####YY#####ee##    ###
              ####oo############oo#### #aaa#
              ####aaaaabbooooooooo#### #aab#
              ##aaaabbbccooooooooooo##  abb#
            ####aabb##oooooooo##oooo####bbb#
            ##aabbco##oooooooo##oooooo##bbc#
            ##abbcoo##oooooooo##oooooo##bcc#
            ##bbcooo##oooooooo##oooooo##ccc#
            ##bcpppooooo#oo#ooooopppoo##cca#
            ##ccoooooooo####oooooooooo##caa#
            ####oooooooooooooooooooo####aa#
              ####oooooooooooooooo########
              ####oooooooooooooooo####
                ##oo############oo##
                ##oo############oo##
                ######        ######
                ######        ######
            """),
        PetSkin("mushroom", "蘑菇", ["r": 0xF0544A, "w": 0xFFFFFF, "c": 0xFFF1DA, "d": 0xF2D9B8, "p": 0xFFA3A0], eyes: .init(row: 14), """


                    ############
                  ################
                ####rrrrwwwwrrrr####
               ###rrrrrwwwwwwrrrrr###
              ###rwwrrrwwwwwwrrrwwr###
             ###rwwwwrrrwwwwrrrwwwwr###
             ##rrwwwwrrrrrrrrrrwwwwrr##
            ###rrrwwrrrrrrrrrrrrwwrrr###
            ##wwrrrrrrwwrrrrwwrrrrrrww##
            ##wwrrrrrrwwrrrrwwrrrrrrww##
            ############################
              ####dddddddddddddddd####
                ##cc##cccccccc##cc##
                ##cc##cccccccc##cc##
                ##cc##cccccccc##cc##
                ##cc##cccccccc##cc##
               ##pppcccc#cc#ccccppp##
               ##ccccccc####ccccccc##
               ##cccccccccccccccccc##
               ######################
                ####################
            """)
    ]
}
