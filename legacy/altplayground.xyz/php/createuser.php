<?php 

    // First we execute our common code to connection to the database and start the session 
    require("common.php"); 
     
	$uname = strval($_GET['name']); 
	$pw = strval($_GET['password']);
	 
	if(empty($uname) || empty($pw))
	{
		echo "Failed-Empty";
		die();
	}
	
    //Let's make sure the IP address has not tried a create user (or login) too recently
    //=========================================================================================================
    $ip = $_SERVER['REMOTE_ADDR'];
    $query_ipcheck = "
        SELECT
            time
        FROM iplogintracking
        WHERE
            ip = :ip
        ";

    $queryparams_ipcheck = array(
        ':ip' => $ip
        );

    try 
    { 
        // These two statements run the query against your database table. 
        $stmt_checkip = $db->prepare($query_ipcheck); 
        $result_checkip = $stmt_checkip->execute($queryparams_ipcheck); 
    } 
    catch(PDOException $ex) 
    { 
        echo "Failed-PDOException-IPCHECK";
        die();
    }  

    $datetime_now = new DateTime();
    $datetime_now->getTimestamp();

    $row_checkip = $stmt_checkip->fetch();
    if($row_checkip)
    {
        //IP address found, so we check the time of last login compared to now
        $time_last = strtotime($row_checkip['time']);
        $time_now = strtotime($datetime_now->format('Y-m-d H:i:s'));
        $delta = $time_now - $time_last;

        if($delta < 2) {
            //Login too fast
            //Update last time attempted
            $strdate = $datetime_now->format('Y-m-d H:i:s');
            $query_updateiptime = "
            UPDATE iplogintracking
            SET time= :time
            WHERE ip= :ip";
            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
            );
            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateiptime); 
                $result = $stmt->execute($query_params ); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UPDATEIPTIME-FailedFloodTest";
                die();
            }
            //Fail as this is flood request
            echo "Failed-LastLoginWithin2Seconds";
            die();
        }
        else {
            //OK (just update the ip table with the latest login time)
            //Update last time attempted
            $strdate = $datetime_now->format('Y-m-d H:i:s');
            $query_updateiptime = "
            UPDATE iplogintracking
            SET time= :time
            WHERE ip= :ip";
            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
            );
            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateiptime); 
                $result = $stmt->execute($query_params); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UPDATEIPTIME-PassedFloodTest";
                echo $ex->getMessage();
                die();
            }
        }
    }
    else 
    {
        //IP not found, so we add a row
        $query_insertnewiptime = "
        INSERT INTO iplogintracking(
            ip,
            time
        ) VALUES (
            :ip,
            :time
        )
        ";
        $queryparams_ipcheck = array(
            ':ip' => $ip,
            ':time' => $datetime_now->format('Y-m-d H:i:s')
            );

        try 
        { 
            // Execute the query to create the user 
            $stmt = $db->prepare($query_insertnewiptime); 
            $result = $stmt->execute($queryparams_ipcheck); 
        } 
        catch(PDOException $ex) 
        { 
            echo "Failed-PDOException-NEWIPTIMEADD";
            die();
        } 
    }
    //=========================================================================================================

	 // We will use this SQL query to see whether the username entered by the 
     // user is already in use.  A SELECT query is used to retrieve data from the database. 
     // :username is a special token, we will substitute a real value in its place when 
     // we execute the query. 
        $query = " 
            SELECT 
                1 
            FROM users 
            WHERE 
                username = :username 
        "; 
         
     // This contains the definitions for any special tokens that we place in 
     // our SQL query.  In this case, we are defining a value for the token 
     // :username.  It is possible to insert $_POST['username'] directly into 
     // your $query string; however doing so is very insecure and opens your 
     // code up to SQL injection exploits.  Using tokens prevents this. 
     // For more information on SQL injections, see Wikipedia: 
     // http://en.wikipedia.org/wiki/SQL_Injection 
        $query_params = array( 
            ':username' => $uname 
        ); 
         
        try 
        { 
            // These two statements run the query against your database table. 
            $stmt = $db->prepare($query); 
            $result = $stmt->execute($query_params); 
        } 
        catch(PDOException $ex) 
        { 
			echo "Failed-PDOException";
			die();
            //die("Failed to run query: " . $ex->getMessage()); 
        } 
         
        // The fetch() method returns an array representing the "next" row from 
        // the selected results, or false if there are no more rows to fetch. 
        $row = $stmt->fetch(); 
         
        // If a row was returned, then we know a matching username was found in 
        // the database already and we should not allow the user to continue. 
        if($row) 
        { 
            echo "Failed - Username in use, please log in!";
			die();
        } 
	 
        // An INSERT query is used to add new rows to a database table. 
        // Again, we are using special tokens (technically called parameters) to 
        // protect against SQL injection attacks. 
        $query = " 
            INSERT INTO users ( 
                username, 
                password, 
                salt, 
                trusted,
                highscore
            ) VALUES ( 
                :username, 
                :password, 
                :salt, 
                :trusted,
                :highscore 
            ) 
        "; 
         
        // A salt is randomly generated here to protect again brute force attacks 
        // and rainbow table attacks.  The following statement generates a hex 
        // representation of an 8 byte salt.  Representing this in hex provides 
        // no additional security, but makes it easier for humans to read. 
        // For more information: 
        // http://en.wikipedia.org/wiki/Salt_%28cryptography%29 
        // http://en.wikipedia.org/wiki/Brute-force_attack 
        // http://en.wikipedia.org/wiki/Rainbow_table 
        $salt = dechex(mt_rand(0, 2147483647)) . dechex(mt_rand(0, 2147483647)); 
         
        // This hashes the password with the salt so that it can be stored securely 
        // in your database.  The output of this next statement is a 64 byte hex 
        // string representing the 32 byte sha256 hash of the password.  The original 
        // password cannot be recovered from the hash.  For more information: 
        // http://en.wikipedia.org/wiki/Cryptographic_hash_function 
        $pwhash = hash('sha256',$pw . $salt); 
         
        // Next we hash the hash value 65536 more times.  The purpose of this is to 
        // protect against brute force attacks.  Now an attacker must compute the hash 65537 
        // times for each guess they make against a password, whereas if the password 
        // were hashed only once the attacker would have been able to make 65537 different  
        // guesses in the same amount of time instead of only one. 
        for($round = 0; $round < 65536; $round++) 
        { 
            $pwhash = hash('sha256', $pwhash . $salt); 
        } 
         
        // Here we prepare our tokens for insertion into the SQL query.  We do not 
        // store the original password; only the hashed version of it.  We do store 
        // the salt (in its plaintext form; this is not a security risk). 
		$hScore = 0;
        $trusted = true;
        $query_params = array( 
            ':username' => $uname, 
            ':password' => $pwhash, 
            ':salt' => $salt, 
            ':trusted' => $trusted,
            ':highscore' => $hScore 
        ); 
         
        try 
        { 
            // Execute the query to create the user 
            $stmt = $db->prepare($query); 
            $result = $stmt->execute($query_params); 
        } 
        catch(PDOException $ex) 
        { 
          	echo "Failed-PDOException";
			die();
        } 

            //Now we need to update user list with last login time, the ip address and also set the flag that a new session is avaliable        

            $strdate = $datetime_now->format('Y-m-d H:i:s'); // should already be set from earlier, but do anyway just in case
            $query_updateusertablle = "
            UPDATE users
            SET newsessionavailable = 1, lastlogintime = :time, lastloginip = :ip
            WHERE username = :username
            ";

            $query_params = array(
                ':time' => $strdate,
                ':ip' => $ip,
                ':username' => $uname 
            );

            try 
            { 
                // Execute the query to create the user 
                $stmt = $db->prepare($query_updateusertablle); 
                $result = $stmt->execute($query_params); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException-UpdatingUserTableWithLoginTimeEtc: ". $ex->getMessage();
                die();
            } 


            //Now we need to check that there are not any outstanding sessions. If there are, then we delete them
            $query_check = " 
            DELETE FROM 
                currentsessions 
            WHERE 
                username = :username 
             "; 
         
            $query_params_check = array( 
                ':username' => $uname 
            ); 
         
            try 
            { 
                $stmt_check = $db->prepare($query_check); 
                $result_check = $stmt_check->execute($query_params_check); 
            } 
            catch(PDOException $ex) 
            { 
                echo "Failed-PDOException- Deleting possible sessions";
                echo $ex->getMessage();
                die();
            } 
  
		echo "Success!";
		die();

?> 